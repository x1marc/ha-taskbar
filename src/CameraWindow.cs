using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HaTaskbar
{
    // Kleines Kamerabild, das sich laufend erneuert. Nimmt keinen Fokus, sonst schloesse sich das Aufklappfenster.
    public class CameraWindow : Window
    {
        const double Edge = 12;  // so breit ist der Rand, an dem man die Groesse zieht
        public readonly Item Item;
        readonly Image image = new Image { Stretch = Stretch.Uniform };
        readonly TextBlock note = App.Text("Lade Bild …", 13, "Dim");
        readonly DockPanel caption = new DockPanel();
        readonly Border frame = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Padding = new Thickness(4, 4, 4, 0) };
        readonly Action<CameraWindow> place;
        double width, aspect = 16 / 9.0;
        readonly TextBlock state = App.Text("", 12, "Dim");
        LiveVideo video;
        bool closed, played;

        // Ziehen: sx/sy = angefasste Seite (-1 links/oben, 1 rechts/unten, beide 0 = verschieben)
        bool dragging, changed;
        int sx, sy;
        Point from;
        Rect before;
        double widthBefore;

        public event Action Adjusted;
        public double PictureWidth { get { return image.Width; } }

        public CameraWindow(Item item, double width, Action<CameraWindow> place)
        {
            Item = item;
            this.place = place;
            Title = "HA Kamera";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            FontFamily = App.Ui;
            UseLayoutRounding = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            Left = Top = -10000;

            note.HorizontalAlignment = HorizontalAlignment.Center;
            note.TextWrapping = TextWrapping.Wrap;
            note.Margin = new Thickness(12);
            var pic = new Grid();
            pic.Children.Add(image);
            pic.Children.Add(note);
            TextBlock name = App.Text(item.Name ?? item.Entity, 13, "Fg");
            name.Margin = new Thickness(12, 6, 12, 8);
            caption.Children.Add(name);
            state.Margin = new Thickness(0, 0, 12, 0);
            caption.Children.Add(state);
            var p = new StackPanel();
            p.Children.Add(pic);
            p.Children.Add(caption);
            frame.Child = p;
            frame.SetResourceReference(Border.BackgroundProperty, "Bg");
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            Content = frame;
            SetWidth(width);

            Focusable = false;
            SourceInitialized += delegate { Native.NeverActivate(this); };  // sonst schliesst sich das Aufklappfenster und der Zug bricht ab
            SizeChanged += delegate { if (dragging) KeepAnchor(); else place(this); };
            Closed += delegate { closed = true; StopVideo(); };
            Loaded += delegate { Run(); };
        }

        public void SetWidth(double w)
        {
            width = Math.Max(160, w);
            Fit();
        }

        void Fit()
        {
            double w = Math.Min(width, (SystemParameters.WorkArea.Height - 60) * aspect);
            image.Width = caption.Width = Math.Round(w);
            image.Height = Math.Round(w / aspect);
        }

        // ---------- Verschieben und Groesse ziehen ----------

        public void MakeAdjustable()
        {
            var close = new Button { Content = "✕", Width = 30, Focusable = false, ToolTip = "Schließen", Margin = new Thickness(0, 2, 0, 2) };
            close.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(close, "Kamerabild schließen");
            close.Click += delegate { Close(); };
            DockPanel.SetDock(close, Dock.Right);
            caption.Children.Insert(0, close);
            TextBlock hint = App.Text("Ziehen verschiebt, am Rand ziehen ändert die Größe", 12, "Dim");
            hint.Visibility = Visibility.Hidden;
            caption.Children.Add(hint);
            MouseEnter += delegate { hint.Visibility = Visibility.Visible; };
            MouseLeave += delegate { hint.Visibility = Visibility.Hidden; };

            frame.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                FindSide(e.GetPosition(frame));
                from = OnScreen(e);
                before = new Rect(Left, Top, ActualWidth, ActualHeight);
                widthBefore = image.Width;
                changed = false;
                dragging = frame.CaptureMouse();
            };
            frame.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (dragging) { Drag(OnScreen(e) - from); return; }
                FindSide(e.GetPosition(frame));
                frame.Cursor = sx == 0 && sy == 0 ? Cursors.SizeAll : sy == 0 ? Cursors.SizeWE : sx == 0 ? Cursors.SizeNS
                    : sx == sy ? Cursors.SizeNWSE : Cursors.SizeNESW;
            };
            frame.MouseLeftButtonUp += delegate { frame.ReleaseMouseCapture(); };
            frame.LostMouseCapture += delegate
            {
                if (!dragging) return;
                dragging = false;
                if (!changed) return;
                width = image.Width;
                if (Adjusted != null) Adjusted();
                place(this);
            };
        }

        void FindSide(Point p)
        {
            sx = p.X < Edge ? -1 : p.X > frame.ActualWidth - Edge ? 1 : 0;
            sy = p.Y < Edge ? -1 : p.Y > frame.ActualHeight - Edge ? 1 : 0;
        }

        Point OnScreen(MouseEventArgs e)
        {
            return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(PointToScreen(e.GetPosition(this)));
        }

        void Drag(Vector d)
        {
            if (!changed && Math.Abs(d.X) < 3 && Math.Abs(d.Y) < 3) return;  // ein Klick mit ruhiger Hand verstellt nichts
            changed = true;
            if (sx == 0 && sy == 0)
            {
                Left = before.X + d.X;
                Top = before.Y + d.Y;
                return;
            }
            double h = sx * d.X, v = sy * d.Y * aspect;
            double grow = sy == 0 ? h : sx == 0 ? v : Math.Abs(h) > Math.Abs(v) ? h : v;
            SetWidth(Math.Max(200, Math.Min(SystemParameters.WorkArea.Width - 40, widthBefore + grow)));
        }

        // Die Seite gegenueber bleibt stehen. Wurde nur eine Richtung angefasst, bleibt in der anderen der naehere Bildschirmrand.
        void KeepAnchor()
        {
            if (sx == 0 && sy == 0) return;
            Rect area = SystemParameters.WorkArea;
            bool right = sx < 0 || (sx == 0 && before.X + before.Width / 2 > area.X + area.Width / 2);
            bool bottom = sy < 0 || (sy == 0 && before.Y + before.Height / 2 > area.Y + area.Height / 2);
            Left = right ? before.Right - ActualWidth : before.X;
            Top = bottom ? before.Bottom - ActualHeight : before.Y;
        }

        // ---------- Bild ----------

        async void Run()
        {
            int failed = 0;
            bool broken = false;
            DateTime retry = DateTime.MinValue;
            while (!closed)
            {
                Config cfg = App.Me.Cfg;
                EntityState s;
                App.Me.Client.States.TryGetValue(Item.Entity, out s);
                bool live = cfg.CameraLive && LiveVideo.Possible(s);
                if (video != null && (!live || video.Error != null))
                {
                    // Lief es schon, war es wohl nur unterbrochen: gleich noch einmal
                    broken = live && !played;
                    retry = DateTime.UtcNow.AddSeconds(played ? 1 : 30);
                    StopVideo();
                }
                if (live && video == null && DateTime.UtcNow >= retry) StartVideo();
                if (video != null) video.Width = Pixels();
                bool playing = video != null && video.Playing;
                state.Text = !live ? "" : playing ? "Live" : broken ? "Live nicht verfügbar, einzelne Bilder" : "Live startet …";
                if (playing)
                {
                    broken = false;
                    failed = 0;
                    await Task.Delay(250);
                    continue;
                }
                try
                {
                    byte[] data = await App.Me.Client.Picture(Item.Entity);
                    BitmapImage b = await Task.Run(() => Decode(data));
                    if (closed) return;
                    if (video != null && video.Playing) continue;  // das Video war schneller
                    failed = 0;
                    Show(b);
                }
                catch (Exception)
                {
                    if (closed) return;
                    // Einzelne Aussetzer ueberbrueckt das letzte Bild
                    if (!(video != null && video.Playing) && (image.Source == null || ++failed >= 3))
                    {
                        note.Text = live && !broken ? "Live startet …" : "Kein Bild verfügbar";
                        note.Visibility = Visibility.Visible;
                        image.Source = null;
                    }
                }
                // Kameras ohne Video: so schnell es geht. Waehrend das Video startet, oft genug nachsehen.
                bool fast = cfg.CameraLive && !live && Item.Entity.StartsWith("camera.", StringComparison.Ordinal);
                await Task.Delay(fast ? 200 : live ? 500 : cfg.CameraRefresh * 1000);
            }
        }

        void Show(BitmapSource b)
        {
            image.Source = b;
            note.Visibility = Visibility.Collapsed;
            aspect = (double)b.PixelWidth / b.PixelHeight;
            if (!dragging) Fit();
        }

        int Pixels()
        {
            PresentationSource p = PresentationSource.FromVisual(this);
            return (int)Math.Round(image.Width * (p == null ? 1 : p.CompositionTarget.TransformToDevice.M11));
        }

        void StartVideo()
        {
            played = false;
            video = new LiveVideo(Item.Entity, Pixels());
            video.Picture += b =>
            {
                played = true;
                Show(b);
                state.Text = "Live";
            };
        }

        void StopVideo()
        {
            if (video != null) video.Stop();
            video = null;
        }

        static BitmapImage Decode(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            {
                var b = new BitmapImage();
                b.BeginInit();
                b.CacheOption = BitmapCacheOption.OnLoad;
                b.StreamSource = ms;
                b.EndInit();
                b.Freeze();
                return b;
            }
        }
    }
}
