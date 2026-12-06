using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HaTaskbar
{
    using Dict = Dictionary<string, object>;

    // Farbe eines Lichts: ein Punkt in der Zeile und ein Feld darunter, das sich beim Klick oeffnet
    public class LightColor
    {
        static readonly Color Warm = Color.FromRgb(255, 155, 61), Neutral = Color.FromRgb(255, 228, 206), Cold = Color.FromRgb(214, 226, 255);

        // Farbton in Grad
        static readonly object[][] Hues = {
            new object[] { "Rot", 0.0 }, new object[] { "Orange", 25.0 }, new object[] { "Gelb", 50.0 }, new object[] { "Grün", 120.0 },
            new object[] { "Türkis", 175.0 }, new object[] { "Blau", 235.0 }, new object[] { "Violett", 275.0 }, new object[] { "Pink", 320.0 } };

        readonly string name;
        readonly Action<Dict> call;
        readonly Func<EntityState> state;
        readonly Func<EntityState, bool> usable;
        readonly Ellipse fill = new Ellipse { Width = 18, Height = 18, StrokeThickness = 1 };
        readonly DispatcherTimer send = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        Slider hue, sat, kelvin;
        GradientStop satEnd;
        Dict pending;
        bool updating;

        public readonly Button Dot = new Button { Width = 28, Height = 28, Padding = new Thickness(0) };
        public readonly Border Panel = new Border { Visibility = Visibility.Collapsed, Padding = new Thickness(8, 4, 8, 10) };
        public event Action Opening;

        public LightColor(string name, Func<EntityState> state, Func<EntityState, bool> usable, Action<Dict> call)
        {
            this.name = name;
            this.state = state;
            this.usable = usable;
            this.call = call;
            fill.SetResourceReference(Shape.StrokeProperty, "Dim");
            Dot.Content = fill;
            Dot.ToolTip = L.T("Farbe");
            Dot.SetResourceReference(FrameworkElement.StyleProperty, "Quiet");
            AutomationProperties.SetName(Dot, L.T("Farbe wählen ") + name);
            Dot.Click += delegate { if (Panel.Visibility == Visibility.Visible) Hide(); else Show(); };
            send.Tick += delegate { Flush(); };
            settle.Tick += delegate { settle.Stop(); Update(false); };
        }

        public void Hide() { Panel.Visibility = Visibility.Collapsed; }

        void Show()
        {
            if (Opening != null) Opening();
            if (Panel.Child == null) Build();
            Panel.Visibility = Visibility.Visible;
            Update(false);
            Panel.Dispatcher.BeginInvoke(new Action(Panel.BringIntoView), DispatcherPriority.Background);
        }

        // Auch beim Schliessen des Fensters: die letzte Wahl geht nicht verloren
        public void Flush()
        {
            send.Stop();
            Dict d = pending;
            pending = null;
            if (d != null) call(d);
        }

        public void Stop()
        {
            Flush();
            settle.Stop();
        }

        public void Update(bool reset)
        {
            EntityState s = state();
            Dot.Visibility = Format.HasColor(s) || Format.HasWhite(s) ? Visibility.Visible : Visibility.Collapsed;
            Dot.IsEnabled = Panel.IsEnabled = usable(s);
            // Waehrend des Ziehens und kurz danach (Lampe blendet noch) keine Rueckmeldungen uebernehmen
            if (!reset && (pending != null || settle.IsEnabled)) return;
            double[] rgb = Format.Numbers(s, "rgb_color");
            if (s != null && s.State == "on" && rgb.Length == 3) Paint(Color.FromRgb((byte)rgb[0], (byte)rgb[1], (byte)rgb[2]));
            else
            {
                fill.Fill = Rainbow();
                fill.Opacity = 0.45;
            }
            if (Panel.Child == null) return;
            updating = true;
            double[] hs = Format.Numbers(s, "hs_color");
            if (hue != null && hs.Length == 2)
            {
                if (hs[1] >= 2) hue.Value = hs[0];  // Weiss hat keinen Farbton
                sat.Value = hs[1];
            }
            double? k = s == null ? null : s.N("color_temp_kelvin");
            if (kelvin != null && k != null) kelvin.Value = k.Value;
            updating = false;
            ShowSaturation();
        }

        void Paint(Color c)
        {
            fill.Fill = new SolidColorBrush(c);
            fill.Opacity = 1;
        }

        void Choose(Dict d, Color c)
        {
            pending = d;
            Paint(c);
            send.Stop(); send.Start();
            settle.Stop(); settle.Start();
        }

        void ChooseHs()
        {
            double h = Math.Round(hue.Value) % 360, s = Math.Round(sat.Value);
            ShowSaturation();
            Choose(new Dict { { "hs_color", new[] { h, s } } }, FromHs(h, s));
        }

        void ChooseKelvin(double k)
        {
            Choose(new Dict { { "color_temp_kelvin", (int)Math.Round(k) } }, White((k - 2000) / 4500));
        }

        // ---------- Aufbau ----------

        void Build()
        {
            EntityState st = state();
            bool color = Format.HasColor(st), white = Format.HasWhite(st);
            double min = (st == null ? null : st.N("min_color_temp_kelvin")) ?? 2000, max = (st == null ? null : st.N("max_color_temp_kelvin")) ?? 6500;
            var swatches = new UniformGrid { Rows = 1, Margin = new Thickness(0, 0, 0, 6) };
            var p = new StackPanel();
            p.Children.Add(swatches);
            if (white)
            {
                foreach (object[] w in new[] { new object[] { "Warmweiß", 2700.0 }, new object[] { "Neutralweiß", 4000.0 }, new object[] { "Kaltweiß", 6500.0 } })
                {
                    double k = Math.Max(min, Math.Min(max, (double)w[1]));
                    swatches.Children.Add(Swatch(L.T((string)w[0]), White(((double)w[1] - 2000) / 4500), delegate
                    {
                        Set(delegate { kelvin.Value = k; });
                        ChooseKelvin(k);
                    }));
                }
            }
            else if (color) swatches.Children.Add(Swatch(L.T("Weiß"), Colors.White, delegate { Set(delegate { sat.Value = 0; }); ChooseHs(); }));
            if (color)
            {
                foreach (object[] x in Hues)
                {
                    double h = (double)x[1];
                    swatches.Children.Add(Swatch(L.T((string)x[0]), FromHs(h, 100), delegate { Set(delegate { hue.Value = h; sat.Value = 100; }); ChooseHs(); }));
                }
                hue = Line(p, L.T("Farbe"), L.T("Farbe ") + name, 0, 360, Rainbow());
                hue.Value = 30;
                satEnd = new GradientStop(Colors.Red, 1);
                sat = Line(p, L.T("Sättigung"), L.T("Sättigung ") + name, 0, 100, Fade(satEnd));
                sat.Value = 100;
                hue.ValueChanged += delegate
                {
                    if (updating) return;
                    if (sat.Value < 10) Set(delegate { sat.Value = 100; });  // sonst waere der neue Farbton nicht zu sehen
                    ChooseHs();
                };
                sat.ValueChanged += delegate { if (!updating) ChooseHs(); };
            }
            if (white)
            {
                kelvin = Line(p, L.T("Weißton"), L.T("Weißton ") + name, min, max, new LinearGradientBrush(new GradientStopCollection {
                    new GradientStop(Warm, 0), new GradientStop(Neutral, 0.5), new GradientStop(Cold, 1) }, 0));
                kelvin.SmallChange = 50;
                kelvin.LargeChange = 500;
                kelvin.ValueChanged += delegate { if (!updating) ChooseKelvin(kelvin.Value); };
            }
            Panel.Child = p;
        }

        void Set(Action a)
        {
            updating = true;
            a();
            updating = false;
        }

        void ShowSaturation() { if (hue != null) satEnd.Color = FromHs(hue.Value, 100); }

        Button Swatch(string label, Color c, Action click)
        {
            var e = new Ellipse { Width = 20, Height = 20, Fill = new SolidColorBrush(c), StrokeThickness = 1 };
            e.SetResourceReference(Shape.StrokeProperty, "Line");
            var b = new Button { Content = e, Padding = new Thickness(0), Height = 28, ToolTip = label };
            b.SetResourceReference(FrameworkElement.StyleProperty, "Quiet");
            AutomationProperties.SetName(b, label + " " + name);
            b.Click += delegate { click(); };
            return b;
        }

        // full: Name fuer die Sprachausgabe
        public static Slider Line(StackPanel p, string label, string full, double min, double max, Brush track)
        {
            var sl = new Slider { Minimum = min, Maximum = max, SmallChange = 2, LargeChange = 10, IsMoveToPointEnabled = true, Background = track };
            sl.SetResourceReference(FrameworkElement.StyleProperty, "Gradient");
            AutomationProperties.SetName(sl, full);
            TextBlock t = App.Text(label, 13, "Dim");
            t.Width = 76;
            var d = new DockPanel { Height = 28 };
            d.Children.Add(t);
            sl.VerticalAlignment = VerticalAlignment.Center;
            d.Children.Add(sl);
            p.Children.Add(d);
            return sl;
        }

        // ---------- Farben ----------

        public static LinearGradientBrush Rainbow()
        {
            return new LinearGradientBrush(new GradientStopCollection(Enumerable.Range(0, 7).Select(n => new GradientStop(FromHs(n * 60, 100), n / 6.0))), 0);
        }

        public static Brush Fade(GradientStop end) { return new LinearGradientBrush(new GradientStopCollection { new GradientStop(Colors.White, 0), end }, 0); }

        static Color White(double f)
        {
            f = Math.Max(0, Math.Min(1, f)) * 2;
            return f < 1 ? Mix(Warm, Neutral, f) : Mix(Neutral, Cold, f - 1);
        }

        static Color Mix(Color a, Color b, double f)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * f), (byte)(a.G + (b.G - a.G) * f), (byte)(a.B + (b.B - a.B) * f));
        }

        // Farbton 0-360, Saettigung 0-100, volle Helligkeit
        public static Color FromHs(double h, double s)
        {
            Func<double, byte> ch = n =>
            {
                double k = (n + h / 60) % 6;
                return (byte)Math.Round(255 * (1 - s / 100 * Math.Max(0, Math.Min(1, Math.Min(k, 4 - k)))));
            };
            return Color.FromRgb(ch(5), ch(3), ch(1));
        }
    }
}
