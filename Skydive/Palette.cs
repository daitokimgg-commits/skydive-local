using System.Windows;
using System.Windows.Media;

namespace Skydive;

internal static class Paint
{
    static readonly Dictionary<string, SolidColorBrush> ColorsCache = new();
    public static Color Color(string s) => (Color)ColorConverter.ConvertFromString("#" + s);
    public static SolidColorBrush Ink(string hex)
    {
        if (ColorsCache.TryGetValue(hex, out var cached)) return cached;
        var b = new SolidColorBrush(Color(hex)); b.Freeze();
        return ColorsCache[hex] = b;
    }
    public static Pen Line(string color, double width = 1)
    {
        var p = new Pen(Ink(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        p.Freeze(); return p;
    }
    public static LinearGradientBrush Mix(double angle, params (double at, string color)[] colors)
    {
        var g = new GradientStopCollection();
        foreach (var e in colors) g.Add(new GradientStop(Color(e.color), e.at));
        var b = new LinearGradientBrush(g, angle); b.Freeze(); return b;
    }
    public static RadialGradientBrush Glow(double x, double y, double radius, params (double at, string color)[] colors)
    {
        var b = new RadialGradientBrush { Center = new Point(x, y), GradientOrigin = new Point(x, y), RadiusX = radius, RadiusY = radius };
        foreach (var e in colors) b.GradientStops.Add(new GradientStop(Color(e.color), e.at));
        b.Freeze(); return b;
    }
    private static readonly Dictionary<string, Geometry> Geometries = new();
    public static Geometry Shape(string path)
    {
        if (Geometries.TryGetValue(path, out var ready)) return ready;
        var g = Geometry.Parse(path); g.Freeze(); return Geometries[path] = g;
    }
    public static void Icon(DrawingContext dc, string path, string color, double width)
        => dc.DrawGeometry(null, Line(color, width), Shape(path));
    public static void Ellipse(DrawingContext dc, Brush b, double x, double y, double rx, double ry)
        => dc.DrawEllipse(b, null, new Point(x, y), rx, ry);
    public static void Curve(DrawingContext dc, Pen p, Point a, Point b, Point c)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(a, false, false); ctx.QuadraticBezierTo(b, c, true, true);
        }
        geo.Freeze(); dc.DrawGeometry(null, p, geo);
    }
}
