using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HaTaskbar
{
    // Grosser Verlauf mit Uhrzeiten neben dem Aufklappfenster. Nimmt weder Fokus noch Maus;
    // abgelesen wird ueber die kleine Kurve in der Zeile (PointAt).
    public class ChartWindow : Window
    {
        static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");
        readonly Item item;
        readonly History.Curve curve;
        readonly Canvas plot = new Canvas();
        readonly TextBlock value = App.Text("", 20, "Fg");
        readonly TextBlock when = App.Text("", 12, "Dim");
        readonly Line cross = new Line { StrokeThickness = 1, Visibility = Visibility.Collapsed };
        readonly Ellipse dot = new Ellipse { Width = 12, Height = 12, StrokeThickness = 2 };
        double left, width, height, low, high;
        double? at;

        public ChartWindow(Item item, History.Curve curve, string color, double size, Action<Window> place)
        {
            this.item = item;
            this.curve = curve;
            Title = "HA Verlauf";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Focusable = false;
            IsHitTestVisible = false;
            FontFamily = App.Ui;
            UseLayoutRounding = true;
            SizeToContent = SizeToContent.Height;
            Width = size;
            Left = Top = -10000;
            SourceInitialized += delegate { Native.NeverActivate(this); };
            SizeChanged += delegate { place(this); };

            TextBlock name = App.Text(item.Name ?? item.Entity, 14, "Fg");
            name.FontWeight = FontWeights.SemiBold;
            value.FontWeight = FontWeights.SemiBold;
            value.TextAlignment = when.TextAlignment = TextAlignment.Right;
            var now = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
            now.Children.Add(value);
            now.Children.Add(when);
            var what = new StackPanel();
            what.Children.Add(name);
            what.Children.Add(App.Text("Letzte " + History.Label(curve.Hours), 12, "Dim"));
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            DockPanel.SetDock(now, Dock.Right);
            head.Children.Add(now);
            head.Children.Add(what);

            EntityState s = State();
            TextBlock foot = App.Text("Tiefster Wert " + Text(s, curve.Min) + " (" + Clock(curve.MinX) + "), höchster " + Text(s, curve.Max) + " (" + Clock(curve.MaxX) + ")", 12, "Dim");
            foot.TextWrapping = TextWrapping.Wrap;
            foot.Margin = new Thickness(0, 8, 0, 0);

            var p = new StackPanel { Margin = new Thickness(16, 12, 16, 12) };
            p.Children.Add(head);
            p.Children.Add(plot);
            p.Children.Add(foot);
            var frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = p };
            frame.SetResourceReference(Border.BackgroundProperty, "Bg");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = frame;

            Draw(s, color, size - 34);
            Refresh();
        }

        EntityState State()
        {
            EntityState s;
            App.Me.Client.States.TryGetValue(item.Entity, out s);
            return s;
        }

        string Text(EntityState s, double v) { return s == null ? "–" : Format.Value(item, s.With(v)); }

        DateTime Time(double x) { return curve.Start.AddHours(x * curve.Hours).ToLocalTime(); }

        string Clock(double x)
        {
            DateTime t = Time(x);
            return t.ToString(t.Date == DateTime.Today ? "HH:mm" : "ddd HH:mm", De);
        }

        // x: Stelle im Zeitraum (0..1), null = jetzt
        public void PointAt(double? x)
        {
            at = x;
            Refresh();
        }

        public void Refresh()
        {
            EntityState s = State();
            History.Curve c = curve;
            Point p = c.Fine[c.Fine.Count - 1];
            if (at != null)
            {
                // Statistik: naechster Messpunkt. Einzelwerte gelten, bis sie sich aendern.
                if (c.Steps) p = new Point(at.Value, c.Fine.LastOrDefault(f => f.X <= at.Value).Y);
                else p = c.Fine.OrderBy(f => Math.Abs(f.X - at.Value)).First();
                if (c.Steps && at.Value < c.Fine[0].X) p = c.Fine[0];
            }
            value.Text = at == null ? Format.Value(item, s) : Text(s, p.Y);
            when.Text = at == null ? "Jetzt" : Clock(p.X);
            cross.Visibility = at == null ? Visibility.Collapsed : Visibility.Visible;
            cross.X1 = cross.X2 = X(p.X);
            Canvas.SetLeft(dot, X(p.X) - 6);
            Canvas.SetTop(dot, Y(p.Y) - 6);
        }

        double X(double x) { return left + x * width; }
        double Y(double v) { return 6 + (high - v) / (high - low) * height; }

        // ---------- Zeichnen ----------

        // 1, 2 oder 5 mal Zehnerpotenz, sodass etwa vier Abschnitte entstehen
        static double Step(double range)
        {
            double raw = range / 4, p = Math.Pow(10, Math.Floor(Math.Log10(raw))), f = raw / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 5 ? 5 : 10) * p;
        }

        void Draw(EntityState s, string color, double total)
        {
            double min = curve.Min, max = curve.Max;
            if (max - min < 1e-9)  // immer gleich: Linie in die Mitte
            {
                double pad = Math.Max(1, Math.Abs(min) * 0.05);
                if (min != 0) min -= pad;
                max += pad;
            }
            double step = Step(max - min);
            int a = (int)Math.Floor(min / step + 1e-9), b = (int)Math.Ceiling(max / step - 1e-9);
            low = a * step;
            high = b * step;
            height = Math.Round(total * 0.4);

            Func<double, string> label = Format.Axis(item, s, step, Math.Max(Math.Abs(low), Math.Abs(high)));
            List<TextBlock> names = Enumerable.Range(a, b - a + 1).Select(n => Small(label(n * step))).ToList();
            left = Math.Ceiling(names.Max(t => t.DesiredSize.Width)) + 8;
            width = total - left - 8;
            plot.Height = height + 30;
            for (int n = a; n <= b; n++)
            {
                TextBlock t = names[n - a];
                double y = Math.Round(Y(n * step));
                Rule(left, y, left + width, y);
                Put(t, left - 8 - t.DesiredSize.Width, y - t.DesiredSize.Height / 2);
            }
            Hours(total);

            var line = new Path { StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Data = Outline(false) };
            var area = new Path { Opacity = 0.1, Data = Outline(true) };
            ColorChoice.Apply(area, Shape.FillProperty, color);
            ColorChoice.Apply(line, Shape.StrokeProperty, color);
            ColorChoice.Apply(dot, Shape.FillProperty, color);
            dot.SetResourceReference(Shape.StrokeProperty, "Bg");
            cross.SetResourceReference(Shape.StrokeProperty, "Dim");
            cross.Y1 = 6;
            cross.Y2 = 6 + height;
            foreach (UIElement e in new UIElement[] { area, cross, line, dot }) plot.Children.Add(e);
        }

        // Runde Uhrzeiten; ab drei Tagen steht an Mitternacht der Tag
        void Hours(double total)
        {
            int every = curve.Hours <= 6 ? 1 : curve.Hours <= 24 ? 3 : curve.Hours <= 72 ? 12 : 24;
            DateTime from = Time(0), to = Time(1);
            double free = 0;
            for (DateTime t = from.Date; t <= to; t = t.AddHours(every))
            {
                double x = (t.ToUniversalTime() - curve.Start).TotalHours / curve.Hours;
                if (x < 0 || x > 1) continue;
                double px = Math.Round(X(x));
                Rule(px, 6 + height, px, 10 + height);
                TextBlock l = Small(curve.Hours > 24 && t.Hour == 0 ? t.ToString("ddd d.", De) : t.ToString("HH:mm", De));
                double w = l.DesiredSize.Width, at = px - w / 2;
                if (at < free || at + w > total) continue;
                Put(l, at, 12 + height);
                free = at + w + 8;
            }
        }

        // Bei Luecken in der Statistik wird die Linie unterbrochen
        Geometry Outline(bool filled)
        {
            var g = new StreamGeometry();
            List<Point> f = curve.Fine;
            double floor = Y(low);
            using (StreamGeometryContext c = g.Open())
            {
                for (int i = 0; i < f.Count; i++)
                {
                    var p = new Point(X(f[i].X), Y(f[i].Y));
                    bool first = i == 0 || Broken(i);
                    if (first)
                    {
                        c.BeginFigure(filled ? new Point(p.X, floor) : p, filled, filled);
                        if (filled) c.LineTo(p, false, false);
                    }
                    else
                    {
                        if (curve.Steps) c.LineTo(new Point(p.X, Y(f[i - 1].Y)), !filled, true);
                        c.LineTo(p, !filled, true);
                    }
                    if (filled && (i == f.Count - 1 || Broken(i + 1))) c.LineTo(new Point(p.X, floor), false, false);
                }
            }
            g.Freeze();
            return g;
        }

        bool Broken(int i) { return !curve.Steps && curve.Fine[i].X - curve.Fine[i - 1].X > curve.Gap; }

        static TextBlock Small(string text)
        {
            TextBlock t = App.Text(text, 12, "Dim");
            t.FontFamily = App.Ui;  // schon vor dem Einhaengen richtig messen
            t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return t;
        }

        void Put(UIElement e, double x, double y)
        {
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            plot.Children.Add(e);
        }

        void Rule(double x1, double y1, double x2, double y2)
        {
            var l = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, StrokeThickness = 1, SnapsToDevicePixels = true };
            l.SetResourceReference(Shape.StrokeProperty, "Line");
            plot.Children.Add(l);
        }
    }
}
