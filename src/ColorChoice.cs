using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HaTaskbar
{
    // Knopf mit Farbpunkt; oeffnet fertige Farben und Regler fuer eine eigene.
    // Wert: leer = Standard, Schluessel aus Format.Colors (passt sich hell/dunkel an) oder "#RRGGBB"
    public class ColorChoice : Button
    {
        static readonly string[][] More = { new[] { "#FF4343", "Signalrot" }, new[] { "#FF9F40", "Orange" }, new[] { "#2DD4BF", "Türkis" }, new[] { "#FF6EC7", "Pink" }, new[] { "#9E9E9E", "Grau" } };

        readonly Ellipse dot = new Ellipse { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
        readonly TextBlock label = App.Text("", 13, "Fg");
        readonly Popup popup = new Popup { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Bottom };
        readonly string standard;
        readonly Func<string> standardBrush;  // kann sich in einem anderen Reiter aendern
        readonly Action<string> set;
        Slider hue, sat;
        GradientStop satEnd;
        DateTime closedAt;
        bool updating;
        string value;

        public ColorChoice(string value, string standard, Func<string> standardBrush, Action<string> set)
        {
            this.standard = standard;
            this.standardBrush = standardBrush;
            this.set = set;
            SetResourceReference(StyleProperty, typeof(Button));  // abgeleitete Klassen bekommen den Stil nicht von selbst
            Width = 220;
            HorizontalContentAlignment = HorizontalAlignment.Left;
            var p = new StackPanel { Orientation = Orientation.Horizontal };
            p.Children.Add(dot);
            p.Children.Add(label);
            Content = p;
            popup.PlacementTarget = this;
            popup.Closed += delegate { closedAt = DateTime.UtcNow; };
            Click += delegate
            {
                // Der Klick, der das offene Feld schliesst, soll es nicht gleich wieder oeffnen
                if (DateTime.UtcNow - closedAt < TimeSpan.FromMilliseconds(250)) return;
                if (popup.Child == null) Build();
                popup.IsOpen = true;
            };
            Unloaded += delegate { popup.IsOpen = false; };
            Loaded += delegate { Show(this.value); };
            Show(value);
        }

        // Setzt eine Farbe, die ein Schluessel oder "#RRGGBB" sein kann
        public static void Apply(FrameworkElement e, DependencyProperty p, string color)
        {
            Color c;
            if (TryHex(color, out c)) e.SetValue(p, new SolidColorBrush(c));
            else e.SetResourceReference(p, color);
        }

        public static bool Valid(string s)
        {
            Color c;
            return !string.IsNullOrEmpty(s) && (Format.Colors.Any(x => x[0] == s) || TryHex(s, out c));
        }

        static bool TryHex(string s, out Color c)
        {
            c = Colors.White;
            int n;
            if (s == null || s.Length != 7 || s[0] != '#' ||
                !int.TryParse(s.Substring(1), System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out n)) return false;
            c = Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
            return true;
        }

        void Show(string v)
        {
            value = Valid(v) ? v : "";
            string[] known = Format.Colors.Concat(More).FirstOrDefault(x => x[0] != "" && x[0] == value);
            label.Text = value == "" ? standard : known != null ? known[1] : "Eigene Farbe";
            Apply(dot, Shape.FillProperty, value == "" ? standardBrush() : value);
        }

        void Choose(string v)
        {
            Show(v);
            set(v == "" ? null : v);
        }

        void Build()
        {
            var swatches = new UniformGrid { Rows = 1 };
            foreach (string[] x in Format.Colors.Where(c => c[0] != "").Concat(More))
            {
                string key = x[0];
                var e = new Ellipse { Width = 20, Height = 20 };
                Apply(e, Shape.FillProperty, key);
                var b = new Button { Content = e, Width = 28, Height = 28, Padding = new Thickness(0), ToolTip = x[1] };
                b.SetResourceReference(StyleProperty, "Quiet");
                AutomationProperties.SetName(b, x[1]);
                b.Click += delegate { Choose(key); popup.IsOpen = false; };
                swatches.Children.Add(b);
            }
            var p = new StackPanel { Width = 290 };
            p.Children.Add(swatches);

            hue = Line(p, "Farbe", 360, LightColor.Rainbow());
            satEnd = new GradientStop(Colors.Red, 1);
            sat = Line(p, "Sättigung", 100, new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), satEnd }, 0));
            double h = 200, s = 70;
            var now = dot.Fill as SolidColorBrush;
            if (now != null) ToHs(now.Color, ref h, ref s);
            hue.Value = h;
            sat.Value = s;
            satEnd.Color = LightColor.FromHs(h, 100);
            RoutedPropertyChangedEventHandler<double> own = delegate
            {
                if (updating) return;
                if (sat.Value < 10 && hue.IsKeyboardFocusWithin) { updating = true; sat.Value = 70; updating = false; }
                satEnd.Color = LightColor.FromHs(hue.Value, 100);
                Color c = LightColor.FromHs(hue.Value % 360, sat.Value);
                Choose(string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B));
            };
            hue.ValueChanged += own;
            sat.ValueChanged += own;

            var reset = new Button { Content = standard, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), FontSize = 13 };
            reset.Click += delegate { Choose(""); popup.IsOpen = false; };
            p.Children.Add(reset);

            var box = new Border { Child = p, Padding = new Thickness(12), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            TextElement.SetFontFamily(box, App.Ui);
            box.SetResourceReference(Border.BackgroundProperty, "Card");
            box.SetResourceReference(Border.BorderBrushProperty, "Line");
            popup.Child = box;
        }

        static Slider Line(StackPanel p, string text, double max, Brush track)
        {
            var sl = new Slider { Maximum = max, SmallChange = 2, LargeChange = 10, IsMoveToPointEnabled = true, Background = track, VerticalAlignment = VerticalAlignment.Center };
            sl.SetResourceReference(StyleProperty, "Gradient");
            AutomationProperties.SetName(sl, text);
            TextBlock t = App.Text(text, 13, "Dim");
            t.Width = 76;
            var d = new DockPanel { Height = 30 };
            d.Children.Add(t);
            d.Children.Add(sl);
            p.Children.Add(d);
            return sl;
        }

        static void ToHs(Color c, ref double h, ref double s)
        {
            double max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B)), d = max - min;
            if (d == 0) return;  // Grau hat keinen Farbton
            h = max == c.R ? (c.G - c.B) / d : max == c.G ? 2 + (c.B - c.R) / d : 4 + (c.R - c.G) / d;
            h = (h * 60 + 360) % 360;
            s = d / max * 100;
        }
    }
}
