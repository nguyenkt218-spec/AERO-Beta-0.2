using System.Windows;
using System.Windows.Media;

namespace AeroBeta;
public sealed class HistoryChart : FrameworkElement
{
    readonly List<(DateTime Time,double Ram,double? Vram)> points=new();
    internal void Add(double ram,double? vram)
    {
        var now=DateTime.Now; points.Add((now,ram,vram));
        points.RemoveAll(p=>(now-p.Time).TotalSeconds>300);
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        double w=ActualWidth,h=ActualHeight; if(w<2 || h<2) return;
        var grid=new Pen(new SolidColorBrush(Color.FromRgb(48,69,91)),1);
        for(int i=0;i<=3;i++) {double y=1+(h-2)*i/3; dc.DrawLine(grid,new Point(0,y),new Point(w,y));}
        var now=DateTime.Now;
        void Line(bool ram,Color color) {
            var pen=new Pen(new SolidColorBrush(color),2.2) {LineJoin=PenLineJoin.Round};
            Point? last=null;
            foreach(var p in points) {
                double? v=ram ? p.Ram : p.Vram;
                if(v==null) {last=null;continue;}
                double x=w*(1-Math.Clamp((now-p.Time).TotalSeconds/300,0,1));
                var pt=new Point(x,h-1-Math.Clamp(v.Value,0,1)*(h-2));
                if(last is Point prev) dc.DrawLine(pen,prev,pt);
                else dc.DrawEllipse(pen.Brush,null,pt,2,2);
                last=pt;
            }
        }
        Line(true,Color.FromRgb(97,220,233)); Line(false,Color.FromRgb(88,168,255));
    }
}