// Tolly, the lamp-keeper drawing of these projects. Original artwork, and only a picture: PerfLimiter has no AI in it.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace PerfLimiter.Ui
{
    internal static class Tolly
    {
        internal static Image Picture(double height)
        {
            var all = new DrawingGroup(); all.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 120, 132))));
            Brush Of(string c) { if (c == "") return null; var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return b; }
            foreach (var (d, fill, line, width) in Shapes)
                all.Children.Add(new GeometryDrawing(Of(fill), line == "" ? null : new Pen(Of(line), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, Geometry.Parse(d)));
            all.Freeze(); var p = new Image { Source = new DrawingImage(all), Height = height, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(p, "Tolly, a small copper and teal lantern robot"); return p;
        }
        static readonly (string Path, string Fill, string Line, double Width)[] Shapes =
        {
            ("M10 58A50 50 0 1 1 110 58A50 50 0 1 1 10 58Z", "#33F7E3B6", "", 0),
            ("M50 14a10 10 0 0 1 20 0", "", "#FF8A4A22", 4),
            ("M27 36c2-14 16-22 33-22s31 8 33 22z", "#FFC8743A", "", 0),
            ("M35 31c4-8 13-12 22-12", "", "#73FFFFFF", 3),
            ("M25.5 35H94.5A3.5 3.5 0 0 1 98 38.5V38.5A3.5 3.5 0 0 1 94.5 42H25.5A3.5 3.5 0 0 1 22 38.5V38.5A3.5 3.5 0 0 1 25.5 35Z", "#FF8A4A22", "", 0),
            ("M38 42H82A9 9 0 0 1 91 51V69A9 9 0 0 1 82 78H38A9 9 0 0 1 29 69V51A9 9 0 0 1 38 42Z", "#FFFFF3D6", "", 0),
            ("M38 42H82A9 9 0 0 1 91 51V69A9 9 0 0 1 82 78H38A9 9 0 0 1 29 69V51A9 9 0 0 1 38 42Z", "#CCF7E3B6", "", 0),
            ("M34 72V50q0-4 4-4h5", "", "#B3FFFFFF", 2.5),
            ("M49.5 51H49.5A3.5 3.5 0 0 1 53 54.5V61.5A3.5 3.5 0 0 1 49.5 65H49.5A3.5 3.5 0 0 1 46 61.5V54.5A3.5 3.5 0 0 1 49.5 51Z", "#FF0B2F35", "", 0),
            ("M70.5 51H70.5A3.5 3.5 0 0 1 74 54.5V61.5A3.5 3.5 0 0 1 70.5 65H70.5A3.5 3.5 0 0 1 67 61.5V54.5A3.5 3.5 0 0 1 70.5 51Z", "#FF0B2F35", "", 0),
            ("M27.5 77H92.5A3.5 3.5 0 0 1 96 80.5V80.5A3.5 3.5 0 0 1 92.5 84H27.5A3.5 3.5 0 0 1 24 80.5V80.5A3.5 3.5 0 0 1 27.5 77Z", "#FF8A4A22", "", 0),
            ("M31 84h58l5 28q0 6-6 6H32q-6 0-6-6z", "#FF0F5C63", "", 0),
            ("M27 105h66l1 7q0 6-6 6H32q-6 0-6-6z", "#FF0A3C43", "", 0),
            ("M52.5 96A7.5 7.5 0 1 1 67.5 96A7.5 7.5 0 1 1 52.5 96Z", "#FFC8743A", "", 0),
            ("M56.500 92.500h7l-4 7.500", "", "#FFFFF3D6", 2),
            ("M29 90q-13 3-13 15", "", "#FF0A3C43", 6),
            ("M91 90q13-3 14-16", "", "#FF0A3C43", 6),
            ("M105 74V52", "#FF000000", "#FF8A4A22", 3),
            ("M106 52l12 5-12 6z", "#FFC8743A", "", 0),
            ("M41 117H49A4 4 0 0 1 53 121V122A4 4 0 0 1 49 126H41A4 4 0 0 1 37 122V121A4 4 0 0 1 41 117Z", "#FF8A4A22", "", 0),
            ("M71 117H79A4 4 0 0 1 83 121V122A4 4 0 0 1 79 126H71A4 4 0 0 1 67 122V121A4 4 0 0 1 71 117Z", "#FF8A4A22", "", 0),
        };
    }
}
