using System.Runtime.InteropServices;

namespace AeroBeta;
internal sealed class VramMonitor : IDisposable
{
    IntPtr query,counter;
    const uint MoreData=0x800007D2, FormatLarge=0x400;
    [StructLayout(LayoutKind.Sequential)] struct CounterValue {public uint Status; public long Value;}
    [StructLayout(LayoutKind.Sequential)] struct CounterItem {public IntPtr Name; public CounterValue Data;}
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhOpenQueryW(string? source,IntPtr user,out IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint size,out uint count,IntPtr buffer);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    internal long? Read()
    {
        try {
            if(query==IntPtr.Zero) {
                if(PdhOpenQueryW(null,IntPtr.Zero,out query)!=0) {query=IntPtr.Zero; return null;}
                if(PdhAddEnglishCounterW(query,@"\GPU Adapter Memory(*)\Dedicated Usage",IntPtr.Zero,out counter)!=0) {Dispose(); return null;}
            }
            if(PdhCollectQueryData(query)!=0) return null;
            uint size=0; uint status=PdhGetFormattedCounterArrayW(counter,FormatLarge,ref size,out _,IntPtr.Zero);
            if(status!=MoreData || size==0 || size>1048576) return null;
            IntPtr buffer=Marshal.AllocHGlobal((int)size);
            try {
                if(PdhGetFormattedCounterArrayW(counter,FormatLarge,ref size,out uint count,buffer)!=0) return null;
                long sum=0; int stride=Marshal.SizeOf<CounterItem>(); bool valid=false;
                for(int i=0;i<count;i++) {
                    var item=Marshal.PtrToStructure<CounterItem>(IntPtr.Add(buffer,i*stride));
                    if(item.Data.Status<=1 && item.Data.Value>=0) {sum+=item.Data.Value; valid=true;}
                }
                return valid ? sum : null;
            } finally {Marshal.FreeHGlobal(buffer);}
        } catch(DllNotFoundException) {return null;} catch(EntryPointNotFoundException) {return null;}
    }
    public void Dispose() {if(query!=IntPtr.Zero) PdhCloseQuery(query); query=counter=IntPtr.Zero;}
}
internal static class ForegroundDisplay
{
    [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct MonitorInfo {public int Size; public Rect Monitor,Work; public uint Flags;}
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window,uint flags);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr monitor,ref MonitorInfo info);
    internal static bool IsFullscreen(IntPtr ownWindow)
    {
        var window=GetForegroundWindow();
        if(window==IntPtr.Zero || window==ownWindow || !GetWindowRect(window,out var r)) return false;
        var monitor=MonitorFromWindow(window,2); var info=new MonitorInfo {Size=Marshal.SizeOf<MonitorInfo>()};
        if(monitor==IntPtr.Zero || !GetMonitorInfoW(monitor,ref info)) return false;
        var m=info.Monitor;
        return r.Left<=m.Left+2 && r.Top<=m.Top+2 && r.Right>=m.Right-2 && r.Bottom>=m.Bottom-2;
    }
}