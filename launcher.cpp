#include <windows.h>
#include <shellapi.h>
#include <string>
#include <vector>
#include <cstring>
#include <cstdint>
static void fail(const wchar_t* msg){MessageBoxW(nullptr,msg,L"AERO Beta 0.2",MB_OK|MB_ICONERROR);}
static bool folder(const std::wstring& p){return CreateDirectoryW(p.c_str(),nullptr) || GetLastError()==ERROR_ALREADY_EXISTS;}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,LPWSTR,int){
    wchar_t path[32768]; DWORD n=GetModuleFileNameW(nullptr,path,32768);
    if(!n || n>=32768){fail(L"Khong doc duoc duong dan AERO.");return 1;}
    std::wstring root(path,n); root=root.substr(0,root.find_last_of(L"\\/"));
    std::wstring runtime=root+L"\\AERO-Beta-0.2-runtime", temp=runtime+L"\\temp", bundle=runtime+L"\\dotnet";
    if(!folder(runtime)||!folder(temp)||!folder(bundle)){fail(L"Khong tao duoc thu muc chay. Hay dat AERO tren o dia co quyen ghi.");return 1;}
    HRSRC resource=FindResourceW(instance,MAKEINTRESOURCEW(1),MAKEINTRESOURCEW(10));
    if(!resource){fail(L"Thieu du lieu ung dung.");return 1;}
    HGLOBAL loaded=LoadResource(instance,resource); const char* bytes=(const char*)LockResource(loaded);
    DWORD size=SizeofResource(instance,resource);
    if(!bytes || !size){fail(L"Khong doc duoc du lieu ung dung.");return 1;}
    // Keep rebuilt cores in separate cache files.
    uint64_t version=14695981039346656037ull;
    for(DWORD i=0;i<size;i++){version^=(unsigned char)bytes[i];version*=1099511628211ull;}
    std::wstring exe=runtime+L"\\AERO-core-0.2-"+std::to_wstring(version)+L".exe";
    HANDLE file=CreateFileW(exe.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(file==INVALID_HANDLE_VALUE){
        file=CreateFileW(exe.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
        if(file==INVALID_HANDLE_VALUE){fail(L"Khong tao duoc tep chay.");return 1;}
        DWORD written=0; BOOL ok=WriteFile(file,bytes,size,&written,nullptr); CloseHandle(file);
        if(!ok || written!=size){fail(L"Khong ghi duoc tep chay.");return 1;}
    }else{
        LARGE_INTEGER length={}; bool match=GetFileSizeEx(file,&length) && length.QuadPart==size;
        std::vector<char> buf(65536); DWORD pos=0;
        while(match && pos<size){DWORD count=0, want=(size-pos<buf.size()?size-pos:(DWORD)buf.size());
            if(!ReadFile(file,buf.data(),want,&count,nullptr)||count!=want||memcmp(buf.data(),bytes+pos,count)!=0) match=false;
            pos+=count; if(!count)break;}
        CloseHandle(file);
        if(!match){fail(L"Thu muc chay da co tep khac. Hay doi ten thu muc runtime khi AERO da dong.");return 1;}
    }
    std::wstring home=root+L"\\AERO-Beta-0.2-data";
    SetEnvironmentVariableW(L"AERO_HOME",home.c_str());
    SetEnvironmentVariableW(L"DOTNET_BUNDLE_EXTRACT_BASE_DIR",bundle.c_str());
    SetEnvironmentVariableW(L"TEMP",temp.c_str()); SetEnvironmentVariableW(L"TMP",temp.c_str());
    const wchar_t* tail=GetCommandLineW();
    if(*tail==L'"'){tail++;while(*tail && *tail!=L'"')tail++;if(*tail)tail++;}
    else {while(*tail && *tail!=L' ' && *tail!=L'\t')tail++;}
    std::wstring command=L"\""+exe+L"\""+tail;
    STARTUPINFOW si={};si.cb=sizeof(si);PROCESS_INFORMATION pi={};
    if(!CreateProcessW(exe.c_str(),command.data(),nullptr,nullptr,FALSE,0,nullptr,root.c_str(),&si,&pi)){fail(L"Khong khoi dong duoc AERO.");return 1;}
    CloseHandle(pi.hThread);WaitForSingleObject(pi.hProcess,INFINITE);DWORD code=1;GetExitCodeProcess(pi.hProcess,&code);CloseHandle(pi.hProcess);return (int)code;
}