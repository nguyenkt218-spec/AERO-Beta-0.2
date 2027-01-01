using System.Reflection;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AeroBeta;
[StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
internal struct GpuStats
{
    public ulong OriginalBytes, CompressedBytes;
    public double EncodeMs, DecodeMs;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Name;
    public ulong DedicatedBytes;
}
internal static class GpuBridge
{
    static IntPtr library;
    static string? tempDir, dllPath;
    static readonly object Gate=new();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet=CharSet.Unicode)] delegate int InfoFn(out GpuStats stats, StringBuilder error, int cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet=CharSet.Unicode)] delegate IntPtr CompressFn(byte[] data, uint length, out GpuStats stats, StringBuilder error, int cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet=CharSet.Unicode)] delegate int RestoreFn(IntPtr session, byte[] output, uint length, out double ms, StringBuilder error, int cap);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void FreeFn(IntPtr session);
    static T Get<T>(string name) where T:Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library,name));
    static void EnsureLoaded()
    {
        lock(Gate) {
            if(library!=IntPtr.Zero) return;
            tempDir=Path.Combine(Path.GetTempPath(),"AERO-Beta-0.2-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir); dllPath=Path.Combine(tempDir,"AeroGpu.dll");
            using var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("AeroBeta.AeroGpu.dll") ?? throw new FileNotFoundException("Thiếu mô-đun GPU.");
            using(var dest=File.Create(dllPath)) src.CopyTo(dest);
            library=NativeLibrary.Load(dllPath);
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong TotalFn();
    internal static ulong DedicatedTotal() { EnsureLoaded(); return Get<TotalFn>("AeroGpuDedicatedTotal")(); }
    internal static GpuStats Info()
    {
        EnsureLoaded(); var e=new StringBuilder(1024);
        if(Get<InfoFn>("AeroGpuInfo")(out var s,e,e.Capacity)==0) throw new InvalidOperationException(e.ToString()); return s;
    }
    internal static (GpuSession Session,GpuStats Stats) Compress(byte[] data)
    {
        EnsureLoaded(); var e=new StringBuilder(1024);
        var handle=Get<CompressFn>("AeroGpuCompress")(data,(uint)data.Length,out var s,e,e.Capacity);
        if(handle==IntPtr.Zero) throw new InvalidOperationException(e.ToString()); return (new GpuSession(handle,data.Length),s);
    }
    internal static (byte[] Data,double Ms) Restore(IntPtr handle,int length)
    {
        var data=new byte[length]; var e=new StringBuilder(1024);
        if(Get<RestoreFn>("AeroGpuRestore")(handle,data,(uint)length,out double ms,e,e.Capacity)==0) throw new InvalidOperationException(e.ToString());
        return (data,ms);
    }
    internal static void Free(IntPtr handle) { if(handle!=IntPtr.Zero && library!=IntPtr.Zero) Get<FreeFn>("AeroGpuFree")(handle); }
    internal static void Shutdown()
    {
        lock(Gate) {
            if(library!=IntPtr.Zero) {NativeLibrary.Free(library); library=IntPtr.Zero;}
            try {if(dllPath!=null && File.Exists(dllPath)) File.Delete(dllPath); if(tempDir!=null && Directory.Exists(tempDir)) Directory.Delete(tempDir); } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
    }
}
internal sealed class GpuSession : IDisposable
{
    IntPtr handle; readonly int length;
    internal GpuSession(IntPtr h,int len) {handle=h; length=len;}
    internal (byte[] Data,double Ms) Restore() => handle==IntPtr.Zero ? throw new ObjectDisposedException(nameof(GpuSession)) : GpuBridge.Restore(handle,length);
    public void Dispose() {if(handle!=IntPtr.Zero) {GpuBridge.Free(handle);handle=IntPtr.Zero;}}
}
[StructLayout(LayoutKind.Sequential)]
internal struct MemoryStatus
{
    public uint Length,Load;
    public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,AvailableExtendedVirtual;
    [DllImport("kernel32.dll",SetLastError=true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    internal static MemoryStatus Read() { var s=new MemoryStatus {Length=(uint)Marshal.SizeOf<MemoryStatus>()}; if(!GlobalMemoryStatusEx(ref s)) throw new InvalidOperationException("Không đọc được RAM."); return s; }
}
