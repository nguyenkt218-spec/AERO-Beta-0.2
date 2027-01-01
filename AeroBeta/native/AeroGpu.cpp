#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <wrl/client.h>
#include <vector>
#include <cstdint>
#include <cstring>
#include <string>
#include <algorithm>
#include <cstdio>
using Microsoft::WRL::ComPtr;

struct GpuStats { uint64_t originalBytes, compressedBytes; double encodeMs, decodeMs; wchar_t name[128]; uint64_t dedicatedBytes; };
struct Session {
    ComPtr<ID3D11Device> device; ComPtr<ID3D11DeviceContext> context;
    ComPtr<ID3D11ComputeShader> decode;
    ComPtr<ID3D11Buffer> packed, offsets, constants;
    ComPtr<ID3D11ShaderResourceView> packedView, offsetsView;
    UINT blocks=0, length=0;
};
static void fail(HRESULT hr, const char* where) { if(FAILED(hr)) { char s[160]; sprintf_s(s,"%s (0x%08X)",where,(unsigned)hr); throw std::string(s); } }
static void errorText(wchar_t* dst,int cap,const std::string& s) { if(dst && cap>0) { MultiByteToWideChar(CP_UTF8,0,s.c_str(),-1,dst,cap); dst[cap-1]=0; } }
static double now() { LARGE_INTEGER t,f; QueryPerformanceCounter(&t); QueryPerformanceFrequency(&f); return 1000.0*t.QuadPart/f.QuadPart; }
static const char* shader=R"(
StructuredBuffer<uint> src : register(t0);
StructuredBuffer<uint> offsets : register(t1);
RWStructuredBuffer<uint> dst : register(u0);
cbuffer Params : register(b0) { uint blocks; uint3 pad; };
[numthreads(64,1,1)] void Encode(uint3 id:SV_DispatchThreadID) {
    uint b=id.x; if(b>=blocks)return;
    uint mask=0, n=0, base=b*33;
    for(uint i=0;i<32;i++){uint v=src[b*32+i]; if(v!=0){mask|=(1u<<i); dst[base+1+n]=v; n++;}}
    dst[base]=mask;
}
[numthreads(64,1,1)] void Decode(uint3 id:SV_DispatchThreadID) {
    uint b=id.x; if(b>=blocks)return;
    uint start=offsets[b], mask=src[start], n=0;
    for(uint i=0;i<32;i++){uint v=0; if(mask & (1u<<i)){v=src[start+1+n];n++;} dst[b*32+i]=v;}
}
)";
static ComPtr<ID3D11ComputeShader> compile(Session& s,const char* entry) {
    ComPtr<ID3DBlob> code,errors;
    HRESULT hr=D3DCompile(shader,strlen(shader),nullptr,nullptr,nullptr,entry,"cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&code,&errors);
    if(FAILED(hr) && errors) throw std::string((const char*)errors->GetBufferPointer(),errors->GetBufferSize());
    fail(hr,"D3DCompile"); ComPtr<ID3D11ComputeShader> out;
    fail(s.device->CreateComputeShader(code->GetBufferPointer(),code->GetBufferSize(),nullptr,&out),"CreateComputeShader"); return out;
}
static ComPtr<ID3D11Buffer> buffer(Session& s,UINT words,UINT flags,const void* data=nullptr) {
    D3D11_BUFFER_DESC d={}; d.ByteWidth=words*4; d.Usage=D3D11_USAGE_DEFAULT; d.BindFlags=flags;
    d.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED; d.StructureByteStride=4;
    D3D11_SUBRESOURCE_DATA init={}; init.pSysMem=data; ComPtr<ID3D11Buffer> b;
    fail(s.device->CreateBuffer(&d,data?&init:nullptr,&b),"CreateBuffer"); return b;
}
static ComPtr<ID3D11ShaderResourceView> srv(Session& s,ID3D11Buffer* b,UINT words) {
    D3D11_SHADER_RESOURCE_VIEW_DESC d={}; d.Format=DXGI_FORMAT_UNKNOWN; d.ViewDimension=D3D11_SRV_DIMENSION_BUFFER; d.Buffer.NumElements=words;
    ComPtr<ID3D11ShaderResourceView> v; fail(s.device->CreateShaderResourceView(b,&d,&v),"CreateSRV"); return v;
}
static ComPtr<ID3D11UnorderedAccessView> uav(Session& s,ID3D11Buffer* b,UINT words) {
    D3D11_UNORDERED_ACCESS_VIEW_DESC d={}; d.Format=DXGI_FORMAT_UNKNOWN; d.ViewDimension=D3D11_UAV_DIMENSION_BUFFER; d.Buffer.NumElements=words;
    ComPtr<ID3D11UnorderedAccessView> v; fail(s.device->CreateUnorderedAccessView(b,&d,&v),"CreateUAV"); return v;
}
static void dispatch(Session& s,ID3D11ComputeShader* shader,ID3D11ShaderResourceView* a,ID3D11ShaderResourceView* b,ID3D11UnorderedAccessView* out) {
    ID3D11ShaderResourceView* inputs[2]={a,b}; ID3D11Buffer* c=s.constants.Get();
    s.context->CSSetShader(shader,nullptr,0); s.context->CSSetConstantBuffers(0,1,&c);
    s.context->CSSetShaderResources(0,2,inputs); s.context->CSSetUnorderedAccessViews(0,1,&out,nullptr);
    s.context->Dispatch((s.blocks+63)/64,1,1);
    ID3D11ShaderResourceView* nulls[2]={}; ID3D11UnorderedAccessView* nil=nullptr;
    s.context->CSSetShaderResources(0,2,nulls); s.context->CSSetUnorderedAccessViews(0,1,&nil,nullptr); s.context->CSSetShader(nullptr,nullptr,0);
}
static void readBuffer(Session& s,ID3D11Buffer* src,void* dst,UINT bytes) {
    D3D11_BUFFER_DESC d={}; src->GetDesc(&d); d.Usage=D3D11_USAGE_STAGING; d.BindFlags=0; d.CPUAccessFlags=D3D11_CPU_ACCESS_READ; d.MiscFlags=0; d.StructureByteStride=0;
    ComPtr<ID3D11Buffer> staging; fail(s.device->CreateBuffer(&d,nullptr,&staging),"CreateStaging");
    s.context->CopyResource(staging.Get(),src); D3D11_MAPPED_SUBRESOURCE m={};
    fail(s.context->Map(staging.Get(),0,D3D11_MAP_READ,0,&m),"Map"); memcpy(dst,m.pData,bytes); s.context->Unmap(staging.Get(),0);
}
static void init(Session& s,GpuStats* stats) {
    D3D_FEATURE_LEVEL level=D3D_FEATURE_LEVEL_11_0,actual;
    fail(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,&level,1,D3D11_SDK_VERSION,&s.device,&actual,&s.context),"D3D11CreateDevice");
    ComPtr<IDXGIDevice> dx; fail(s.device.As(&dx),"Query DXGI"); ComPtr<IDXGIAdapter> ad; fail(dx->GetAdapter(&ad),"GetAdapter");
    DXGI_ADAPTER_DESC desc={}; fail(ad->GetDesc(&desc),"GetDesc"); wcsncpy_s(stats->name,desc.Description,_TRUNCATE); stats->dedicatedBytes=desc.DedicatedVideoMemory;
}
extern "C" __declspec(dllexport) int __cdecl AeroGpuInfo(GpuStats* stats,wchar_t* err,int cap) {
    if(!stats)return 0; try { *stats={}; Session s; init(s,stats); return 1; } catch(const std::string& e){errorText(err,cap,e);} catch(...){errorText(err,cap,"GPU initialization failed");} return 0;
}
extern "C" __declspec(dllexport) void* __cdecl AeroGpuCompress(const uint8_t* data,uint32_t length,GpuStats* stats,wchar_t* err,int cap) {
    if(!data || !stats || !length || length>64u*1024*1024) {errorText(err,cap,"Invalid input size"); return nullptr;}
    Session* p=nullptr;
    try {
        *stats={}; p=new Session; Session& s=*p; init(s,stats); auto encode=compile(s,"Encode"); s.decode=compile(s,"Decode");
        s.length=length; s.blocks=(length+127)/128; UINT words=s.blocks*32;
        std::vector<uint32_t> padded(words,0); memcpy(padded.data(),data,length);
        auto input=buffer(s,words,D3D11_BIND_SHADER_RESOURCE,padded.data()); auto inputView=srv(s,input.Get(),words);
        auto scratch=buffer(s,s.blocks*33,D3D11_BIND_UNORDERED_ACCESS); auto scratchView=uav(s,scratch.Get(),s.blocks*33);
        D3D11_BUFFER_DESC cd={}; cd.ByteWidth=16; cd.Usage=D3D11_USAGE_DEFAULT; cd.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        UINT params[4]={s.blocks,0,0,0}; D3D11_SUBRESOURCE_DATA ci={}; ci.pSysMem=params;
        fail(s.device->CreateBuffer(&cd,&ci,&s.constants),"Create constants");
        double start=now(); dispatch(s,encode.Get(),inputView.Get(),nullptr,scratchView.Get());
        std::vector<uint32_t> fixed((size_t)s.blocks*33); readBuffer(s,scratch.Get(),fixed.data(),(UINT)fixed.size()*4);
        std::vector<uint32_t> packed, offsets(s.blocks); packed.reserve(words);
        for(UINT b=0;b<s.blocks;b++){ offsets[b]=(UINT)packed.size(); uint32_t mask=fixed[b*33]; packed.push_back(mask);
            UINT n=0; for(UINT i=0;i<32;i++) if(mask&(1u<<i)) n++;
            packed.insert(packed.end(),fixed.begin()+b*33+1,fixed.begin()+b*33+1+n);
        }
        s.packed=buffer(s,(UINT)packed.size(),D3D11_BIND_SHADER_RESOURCE,packed.data()); s.packedView=srv(s,s.packed.Get(),(UINT)packed.size());
        s.offsets=buffer(s,s.blocks,D3D11_BIND_SHADER_RESOURCE,offsets.data()); s.offsetsView=srv(s,s.offsets.Get(),s.blocks);
        stats->originalBytes=length; stats->compressedBytes=(packed.size()+offsets.size())*4; stats->encodeMs=now()-start;
        return p;
    } catch(const std::string& e){errorText(err,cap,e);} catch(...){errorText(err,cap,"GPU compression failed");}
    delete p; return nullptr;
}
extern "C" __declspec(dllexport) int __cdecl AeroGpuRestore(void* handle,uint8_t* output,uint32_t length,double* ms,wchar_t* err,int cap) {
    if(!handle || !output) return 0;
    try { Session& s=*(Session*)handle; if(length!=s.length) throw std::string("Invalid output size");
        auto result=buffer(s,s.blocks*32,D3D11_BIND_UNORDERED_ACCESS); auto view=uav(s,result.Get(),s.blocks*32);
        double start=now(); dispatch(s,s.decode.Get(),s.packedView.Get(),s.offsetsView.Get(),view.Get());
        std::vector<uint8_t> padded((size_t)s.blocks*128); readBuffer(s,result.Get(),padded.data(),(UINT)padded.size()); memcpy(output,padded.data(),length);
        if(ms)*ms=now()-start; return 1;
    } catch(const std::string& e){errorText(err,cap,e);} catch(...){errorText(err,cap,"GPU decompression failed");} return 0;
}
extern "C" __declspec(dllexport) void __cdecl AeroGpuFree(void* handle) { delete (Session*)handle; }

extern "C" __declspec(dllexport) uint64_t __cdecl AeroGpuDedicatedTotal() {
    ComPtr<IDXGIFactory1> factory;
    if(FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)))) return 0;
    uint64_t total=0;
    for(UINT i=0;;i++) {
        ComPtr<IDXGIAdapter1> adapter;
        if(factory->EnumAdapters1(i,&adapter)==DXGI_ERROR_NOT_FOUND) break;
        if(!adapter) break;
        DXGI_ADAPTER_DESC1 desc={};
        if(SUCCEEDED(adapter->GetDesc1(&desc)) && !(desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE))
            total+=desc.DedicatedVideoMemory;
    }
    return total;
}