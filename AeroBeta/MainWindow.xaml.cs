using Microsoft.Win32;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace AeroBeta;
internal sealed class Preferences
{
    public bool Automatic {get;set;}=true;
    public bool CloseToTray {get;set;}=true;
    public bool StartMinimized {get;set;}
    public string Mode {get;set;}="work";
}
internal sealed record TestResult(CpuResult Cpu,GpuSession? Gpu,GpuStats Stats,double Decode,bool Verified,string? Error);
public partial class MainWindow : Window
{
    readonly DispatcherTimer timer=new();
    readonly VramMonitor vram=new();
    readonly Preferences prefs;
    readonly Forms.NotifyIcon tray;
    readonly Drawing.Icon trayImage;
    readonly SolidColorBrush selected=new(Color.FromRgb(35,59,80));
    readonly SolidColorBrush accent=new(Color.FromRgb(97,220,233));
    readonly SolidColorBrush clear=new(Colors.Transparent);
    bool ready,exiting,busy;
    string mode="work";
    ulong gpuTotal;
    string? sourcePath;
    TestResult? result;
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    static Drawing.Icon MakeIcon()
    {
        var resource=Application.GetResourceStream(new Uri("pack://application:,,,/avatar.png")) ?? throw new IOException("Thiếu biểu tượng.");
        using var stream=resource.Stream;
        using var bitmap=new Drawing.Bitmap(stream);
        IntPtr h=bitmap.GetHicon();
        try {return (Drawing.Icon)Drawing.Icon.FromHandle(h).Clone();} finally {DestroyIcon(h);}
    }
    static Preferences LoadPreferences()
    {
        try {return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(Path.Combine(App.DataDirectory,"settings.json"))) ?? new();}
        catch {return new();}
    }
    public MainWindow()
    {
        InitializeComponent();
        prefs=LoadPreferences(); mode=prefs.Mode is "work" or "game" or "pause" ? prefs.Mode : "work";
        AutoMode.IsChecked=prefs.Automatic; CloseToTray.IsChecked=prefs.CloseToTray; StartMinimized.IsChecked=prefs.StartMinimized;
        DataPathText.Text="Thư mục dữ liệu  "+App.DataDirectory;
        trayImage=MakeIcon();
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Mở AERO",null,(_,_)=>Dispatcher.Invoke(ShowWindow));
        menu.Items.Add("Tạm dừng theo dõi",null,(_,_)=>Dispatcher.Invoke(()=>SetMode("pause",true)));
        menu.Items.Add("Thoát AERO",null,(_,_)=>Dispatcher.Invoke(ExitApp));
        tray=new Forms.NotifyIcon {Icon=trayImage,Text="AERO Beta 0.2",ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(ShowWindow);
        timer.Tick+=(_,_)=>Poll();
        try {gpuTotal=GpuBridge.DedicatedTotal();} catch {gpuTotal=0;}
        ready=true; NavigateTo("overview"); ApplyMode(); 
        Loaded+=(_,_)=> {if(prefs.StartMinimized) Hide();};
    }
    void SavePreferences()
    {
        try {Directory.CreateDirectory(App.DataDirectory); File.WriteAllText(Path.Combine(App.DataDirectory,"settings.json"),JsonSerializer.Serialize(prefs,new JsonSerializerOptions {WriteIndented=true}));}
        catch(Exception ex) {MessageBox.Show(this,"Không lưu được cài đặt. "+ex.Message,"AERO",MessageBoxButton.OK,MessageBoxImage.Warning);}
    }
    void Navigate(object sender,RoutedEventArgs e) => NavigateTo((string)((Button)sender).Tag);
    void NavigateTo(string page)
    {
        OverviewPage.Visibility=page=="overview" ? Visibility.Visible : Visibility.Collapsed;
        ActivityPage.Visibility=page=="activity" ? Visibility.Visible : Visibility.Collapsed;
        ModesPage.Visibility=page=="modes" ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility=page=="settings" ? Visibility.Visible : Visibility.Collapsed;
        foreach(var b in new[]{NavOverview,NavActivity,NavModes,NavSettings}) b.Background=(string)b.Tag==page ? selected : clear;
    }
    void SelectMode(object sender,RoutedEventArgs e) => SetMode((string)((Button)sender).Tag,true);
    void SetMode(string value,bool manual)
    {
        mode=value;
        if(manual) {prefs.Automatic=false; AutoMode.IsChecked=false;}
        prefs.Mode=mode; SavePreferences(); ApplyMode();
    }
    void ApplyMode()
    {
        timer.Stop();
        if(mode!="pause") {timer.Interval=TimeSpan.FromSeconds(mode=="game" ? 8 : 3); timer.Start();}
        string status=mode=="pause" ? "Đã tạm dừng" : mode=="game" ? "Chế độ game" : "Đang theo dõi";
        BadgeText.Text=SideStatus.Text=status;
        ModeValue.Text=mode=="pause" ? "Tạm dừng" : mode=="game" ? "Chơi game" : "Theo dõi";
        ModeDetail.Text=mode=="pause" ? "Đã dừng theo dõi" : mode=="game" ? "Đọc mỗi 8 giây" : "Đọc mỗi 3 giây";
        TrayDot.Fill=mode=="pause" ? Brushes.Gray : new SolidColorBrush(Color.FromRgb(85,221,180));
        WorkButton.BorderBrush=mode=="work" ? accent : selected;
        GameButton.BorderBrush=mode=="game" ? accent : selected;
        PauseButton.BorderBrush=mode=="pause" ? accent : selected;
        if(mode!="pause") ReadMetrics();
        else {RamDetail.Text="Đã tạm dừng"; VramDetail.Text="Đã tạm dừng";}
    }
    void Poll()
    {
        if(prefs.Automatic && mode!="pause") {
            bool full=ForegroundDisplay.IsFullscreen(new WindowInteropHelper(this).Handle);
            string next=full ? "game" : "work";
            if(next!=mode) {mode=next; ApplyMode(); return;}
        }
        ReadMetrics();
    }
    void ReadMetrics()
    {
        try {
            var m=MemoryStatus.Read(); double used=m.TotalPhysical-m.AvailablePhysical;
            RamValue.Text=$"{used/1073741824:F1} / {m.TotalPhysical/1073741824.0:F1} GiB";
            RamDetail.Text=$"{m.Load}% đang dùng"; RamBar.Value=m.Load;
            long? usedGpu=vram.Read(); double? ratio=null;
            if(usedGpu is long g && gpuTotal>0) {
                ratio=(double)g/gpuTotal;
                VramValue.Text=$"{g/1073741824.0:F1} / {gpuTotal/1073741824.0:F1} GiB";
                VramDetail.Text=$"{ratio.Value*100:F0}% · tổng GPU"; VramBar.Value=Math.Clamp(ratio.Value*100,0,100);
            } else if(usedGpu is long only) {
                VramValue.Text=$"{only/1073741824.0:F1} GiB"; VramDetail.Text="Tổng GPU · chưa rõ dung lượng"; VramBar.Value=0;
            } else {VramValue.Text="Chưa có"; VramDetail.Text="Windows chưa cung cấp số liệu"; VramBar.Value=0;}
            Chart.Add(used/m.TotalPhysical,ratio);
        } catch {RamValue.Text="Chưa có"; RamDetail.Text="Không đọc được RAM";}
    }
    void SettingsChanged(object sender,RoutedEventArgs e)
    {
        if(!ready) return;
        prefs.Automatic=AutoMode.IsChecked==true; prefs.CloseToTray=CloseToTray.IsChecked==true;
        prefs.StartMinimized=StartMinimized.IsChecked==true;
        if(prefs.Automatic && mode=="pause") {mode="work";prefs.Mode=mode;ApplyMode();}
        SavePreferences();
    }
    void ShowWindow() {Show(); WindowState=WindowState.Normal; Activate();}
    void DragTitle(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left || e.OriginalSource is Button) return;
        if(e.ClickCount==2) {WindowState=WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; return;}
        if(e.LeftButton==MouseButtonState.Pressed) try {DragMove();} catch(InvalidOperationException) {}
    }
    void MinimizeWindow(object sender,RoutedEventArgs e) => WindowState=WindowState.Minimized;
    void MaximizeWindow(object sender,RoutedEventArgs e) => WindowState=WindowState==WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    void CloseWindow(object sender,RoutedEventArgs e) => Close();
    void ShowNotices(object sender,RoutedEventArgs e) => Notices.Show(this);
    void ExitFromSettings(object sender,RoutedEventArgs e) => ExitApp();
    void ExitApp() {if(busy) {ShowWindow(); NavigateTo("activity"); TestStatus.Text="Vui lòng đợi kiểm tra hoàn tất."; return;} exiting=true; Close();}
    void OnClosing(object? sender,CancelEventArgs e)
    {
        if(busy) {e.Cancel=true; TestStatus.Text="Vui lòng đợi kiểm tra hoàn tất."; return;}
        if(!exiting && prefs.CloseToTray) {e.Cancel=true; Hide(); return;}
        timer.Stop(); vram.Dispose(); Release(); tray.Visible=false; tray.Dispose(); trayImage.Dispose();
        Application.Current.Shutdown();
    }
    void ChooseFile(object sender,RoutedEventArgs e)
    {
        var dlg=new OpenFileDialog {Title="Chọn tệp thử nén (tối đa 64 MiB)",CheckFileExists=true};
        if(dlg.ShowDialog(this)!=true) return;
        try {long len=new FileInfo(dlg.FileName).Length; if(len<=0 || len>64L*1024*1024) throw new IOException("Tệp phải lớn hơn 0 và không quá 64 MiB.");
            sourcePath=dlg.FileName; SourceText.Text="Nguồn hiện tại  "+sourcePath;}
        catch(Exception ex) {ShowError(ex);}
    }
    void UseSample(object sender,RoutedEventArgs e) {sourcePath=null; SourceText.Text="Nguồn hiện tại  Dữ liệu mẫu";}
    static TestResult Execute(string? path,int size,int pattern,uint alg,bool gpu)
    {
        byte[] data;
        if(path==null) data=Samples.Make(size,pattern);
        else {using var stream=File.OpenRead(path); if(stream.Length<=0 || stream.Length>64L*1024*1024) throw new IOException("Kích thước tệp không hợp lệ.");
            data=new byte[(int)stream.Length]; stream.ReadExactly(data);}
        var cpu=CpuCodec.Encode(data,alg); GpuSession? session=null; GpuStats stats=default; double decode=0; bool verified=false; string? error=null;
        if(gpu) try {(session,stats)=GpuBridge.Compress(data); var restored=session.Restore(); decode=restored.Ms; verified=data.AsSpan().SequenceEqual(restored.Data);}
        catch(Exception ex) {session?.Dispose(); session=null; error=ex.Message;}
        return new(cpu,session,stats,decode,verified,error);
    }
    static string Describe(long original,long packed,double enc,double dec,bool verified) =>
        $"{original/1048576.0:F3} → {packed/1048576.0:F3} MiB · Tiết kiệm {100.0*(1.0-(double)packed/original):F1}%\nNén {enc:F1} ms · Khôi phục {dec:F1} ms · {(verified ? "Khớp dữ liệu gốc" : "Dữ liệu không khớp")}";
    async void RunTest(object sender,RoutedEventArgs e)
    {
        if(busy) return;
        Release(); busy=true; TestPanel.IsEnabled=false; TestStatus.Text="Đang nén và kiểm tra…";
        int size=new[]{1,8,32}[Math.Max(0,SizeBox.SelectedIndex)]*1024*1024;
        int pattern=Math.Max(0,PatternBox.SelectedIndex);
        uint alg=new uint[]{CpuCodec.Lz4,CpuCodec.Zstd,3,4,5}[Math.Max(0,AlgorithmBox.SelectedIndex)];
        bool gpu=GpuCheck.IsChecked==true; string? path=sourcePath;
        try {
            result=await Task.Run(()=>Execute(path,size,pattern,alg,gpu));
            var c=result.Cpu; CpuResultText.Text=CpuCodec.Name(c.Algorithm)+"\n"+Describe(c.OriginalLength,c.Packed.Length,c.EncodeMs,c.DecodeMs,c.Verified);
            var g=result.Stats;
            GpuResultText.Text=result.Gpu!=null ? "GPU Direct3D 11\n"+Describe((long)g.OriginalBytes,(long)g.CompressedBytes,g.EncodeMs,result.Decode,result.Verified) : result.Error!=null ? "GPU  Không hoàn tất · "+result.Error : "GPU  Đã bỏ qua";
            TestStatus.Text=c.Verified && (!gpu || (result.Gpu!=null && result.Verified)) ? "Kiểm tra hoàn tất." : "Có phần kiểm tra chưa đạt.";
            SaveCpu.IsEnabled=c.Verified; SaveGpu.IsEnabled=result.Gpu!=null && result.Verified;
        } catch(Exception ex) {TestStatus.Text="Không hoàn tất · "+ex.Message;}
        finally {busy=false; TestPanel.IsEnabled=true;}
    }
    void Release()
    {
        result?.Gpu?.Dispose(); result=null;
        CpuResultText.Text="CPU  ·  Chưa có kết quả"; GpuResultText.Text="GPU  ·  Chưa có kết quả";
        SaveCpu.IsEnabled=SaveGpu.IsEnabled=false;
    }
    void ClearResults(object sender,RoutedEventArgs e) {if(busy) return; Release(); TestStatus.Text="Đã giải phóng kết quả.";}
    void SaveBytes(byte[] data)
    {
        Directory.CreateDirectory(App.DataDirectory);
        var dlg=new SaveFileDialog {Title="Lưu bản dữ liệu đã khôi phục",InitialDirectory=App.DataDirectory,FileName=sourcePath==null ? "AERO-khoi-phuc.bin" : Path.GetFileName(sourcePath)};
        if(dlg.ShowDialog(this)!=true) return;
        if(string.Equals(Path.GetPathRoot(dlg.FileName),@"C:\",StringComparison.OrdinalIgnoreCase)) throw new IOException("Hãy lưu trên ổ D hoặc E theo thiết lập của bạn.");
        File.WriteAllBytes(dlg.FileName,data); TestStatus.Text="Đã lưu bản khôi phục.";
    }
    void SaveFromCpu(object sender,RoutedEventArgs e) {try {if(result?.Cpu is {} c) SaveBytes(CpuCodec.Decode(c.Packed,c.OriginalLength,c.Algorithm));} catch(Exception ex) {ShowError(ex);}}
    void SaveFromGpu(object sender,RoutedEventArgs e) {try {if(result?.Gpu is {} g) SaveBytes(g.Restore().Data);} catch(Exception ex) {ShowError(ex);}}
    void ShowError(Exception ex) => MessageBox.Show(this,ex.Message,"AERO",MessageBoxButton.OK,MessageBoxImage.Warning);
}