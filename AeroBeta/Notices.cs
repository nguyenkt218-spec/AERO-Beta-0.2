using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AeroBeta;
internal static class Notices
{
    internal static void Show(Window owner)
    {
        var asm=Assembly.GetExecutingAssembly(); var text=new StringBuilder();
        foreach(string name in asm.GetManifestResourceNames().Where(n=>n.StartsWith("AeroBeta.Notices.",StringComparison.Ordinal)).OrderBy(n=>n)) {
            using var stream=asm.GetManifestResourceStream(name);
            if(stream==null) continue;
            using var reader=new StreamReader(stream);
            text.AppendLine(name["AeroBeta.Notices.".Length..]); text.AppendLine(); text.AppendLine(reader.ReadToEnd()); text.AppendLine();
        }
        var box=new TextBox {Text=text.ToString(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=new SolidColorBrush(Color.FromRgb(21,37,55)),
            Foreground=Brushes.White,Padding=new Thickness(14),BorderThickness=new Thickness(0)};
        var win=new Window {Owner=owner,Title="Thư viện và giấy phép",Width=720,Height=560,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=box};
        win.ShowDialog();
    }
}