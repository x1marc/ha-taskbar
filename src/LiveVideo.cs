using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Playback;
using Windows.Media.Streaming.Adaptive;
using Windows.Web.Http;
using Windows.Web.Http.Filters;

namespace HaTaskbar
{
    using MediaPlayer = Windows.Media.Playback.MediaPlayer;

    // Video einer Kamera. Home Assistant liefert HLS, der in Windows eingebaute Player entschluesselt es,
    // und jedes Bild wird in eine WPF-Bitmap kopiert. So geht es auch im durchsichtigen Fenster.
    public class LiveVideo
    {
        static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(40), StallLimit = TimeSpan.FromSeconds(10);
        readonly string entity;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly object gate = new object();
        readonly DateTime started = DateTime.UtcNow;
        MediaPlayer player;
        AdaptiveMediaSource source;
        VideoFrame frame;
        WriteableBitmap bitmap;
        byte[] pixels, next;
        long lastFrame;          // Ticks, 0 = noch keins
        long checkedAt;          // nur in OnFrame
        int pending;             // 1 = ein Bild wartet auf die Oberflaeche
        volatile bool stopped;
        volatile string error;

        public volatile int Width;                  // gewuenschte Breite in Bildpunkten
        public event Action<BitmapSource> Picture;  // bei neuer Bitmap; danach aendert sich nur ihr Inhalt
        public bool Playing { get { return error == null && Interlocked.Read(ref lastFrame) != 0; } }

        public LiveVideo(string entity, int width)
        {
            this.entity = entity;
            Width = width;
            Start();
        }

        public static bool Possible(EntityState s)
        {
            int f;
            return s != null && int.TryParse(s.A("supported_features"), out f) && (f & 2) != 0;  // CameraEntityFeature.STREAM
        }

        // null = in Ordnung. Auch ein stehengebliebenes Video ist ein Fehler.
        public string Error
        {
            get
            {
                long last = Interlocked.Read(ref lastFrame);
                if (error == null && (last == 0 ? DateTime.UtcNow - started > StartLimit : DateTime.UtcNow.Ticks - last > StallLimit.Ticks)) error = L.T("Keine Bilder");
                return error;
            }
        }

        async void Start()
        {
            try
            {
                string url = await App.Me.Client.StreamUrl(entity);
                var http = new HttpClient(new ShortSegments());
                AdaptiveMediaSourceCreationResult r = null;
                // Schlaeft die Kamera noch, antwortet Home Assistant anfangs mit "nicht gefunden"
                while (!stopped && Error == null)
                {
                    r = await Wait(AdaptiveMediaSource.CreateFromUriAsync(new Uri(url), http));
                    if (r.Status == AdaptiveMediaSourceCreationStatus.Success) break;
                    await Task.Delay(1000);
                }
                if (stopped || error != null)
                {
                    if (r != null && r.MediaSource != null) r.MediaSource.Dispose();
                    return;
                }
                source = r.MediaSource;
                if (source.IsLive && source.MinLiveOffset != null) source.DesiredLiveOffset = source.MinLiveOffset.Value;
                player = new MediaPlayer { IsMuted = true, RealTimePlayback = true, IsVideoFrameServerEnabled = true };
                player.CommandManager.IsEnabled = false;  // sonst steuern die Medientasten dieses Video
                player.MediaFailed += (s, e) => error = e.Error.ToString();
                player.VideoFrameAvailable += OnFrame;
                player.Source = Windows.Media.Core.MediaSource.CreateFromAdaptiveMediaSource(source);
                player.Play();
            }
            catch (Exception e) { error = e.GetBaseException().Message; }
        }

        public void Stop()
        {
            stopped = true;
            Picture = null;
            MediaPlayer p = player;
            player = null;
            // Im Hintergrund: Dispose wartet auf ein gerade laufendes OnFrame
            Task.Run(() =>
            {
                if (p != null) { p.VideoFrameAvailable -= OnFrame; p.Dispose(); }
                if (source != null) source.Dispose();
                lock (gate) { if (frame != null) frame.Dispose(); frame = null; }
            });
        }

        // Laeuft in einem Thread des Players, bis zu 60-mal pro Sekunde
        void OnFrame(MediaPlayer p, object args)
        {
            if (stopped || DateTime.UtcNow.Ticks - checkedAt < 28 * TimeSpan.TicksPerMillisecond) return;
            if (Interlocked.CompareExchange(ref pending, 1, 0) != 0) return;
            try
            {
                int w, h;
                lock (gate)
                {
                    if (stopped) return;
                    double nw = p.PlaybackSession.NaturalVideoWidth, nh = p.PlaybackSession.NaturalVideoHeight;
                    if (nw < 1 || nh < 1) { pending = 0; return; }
                    w = (int)Math.Max(16, Math.Min(Width, nw));
                    h = (int)Math.Max(16, Math.Round(w * nh / nw));
                    if (frame == null || frame.Width != w || frame.Height != h)
                    {
                        if (frame != null) frame.Dispose();
                        frame = null;
                        frame = new VideoFrame(w, h);
                        pixels = new byte[w * h * 4];
                        next = new byte[w * h * 4];
                    }
                    p.CopyFrameToVideoSurface(frame.Surface);
                    frame.Read(next);
                    checkedAt = DateTime.UtcNow.Ticks;
                    // Der Player meldet auch Wiederholungen desselben Bilds: nicht neu zeichnen
                    if (memcmp(next, pixels, new IntPtr(next.Length)) == 0) { pending = 0; return; }
                    byte[] x = pixels;
                    pixels = next;
                    next = x;
                }
                Interlocked.Exchange(ref lastFrame, DateTime.UtcNow.Ticks);
                ui.BeginInvoke(new Action(() => Show(w, h)), DispatcherPriority.Render);
            }
            catch (Exception e)
            {
                error = e.GetBaseException().Message;
                pending = 0;
            }
        }

        [DllImport("msvcrt.dll", CallingConvention = CallingConvention.Cdecl)] static extern int memcmp(byte[] a, byte[] b, IntPtr n);

        void Show(int w, int h)
        {
            if (!stopped)
            {
                bool fresh = bitmap == null || bitmap.PixelWidth != w || bitmap.PixelHeight != h;
                if (fresh) bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                bitmap.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
                if (fresh && Picture != null) Picture(bitmap);
            }
            Interlocked.Exchange(ref pending, 0);
        }

        // AsTask() aus dem Framework passt beim Bauen nicht zu den Beschreibungsdateien von Windows 11
        static Task<T> Wait<T>(IAsyncOperation<T> op)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, status) => Finish(t, status, o.GetResults, () => o.ErrorCode);
            return t.Task;
        }

        static async Task<T> Wait<T, P>(IAsyncOperationWithProgress<T, P> op, CancellationToken ct)
        {
            var t = new TaskCompletionSource<T>();
            op.Completed = (o, status) => Finish(t, status, o.GetResults, () => o.ErrorCode);
            using (ct.Register(op.Cancel)) return await t.Task.ConfigureAwait(false);
        }

        static void Finish<T>(TaskCompletionSource<T> t, AsyncStatus status, Func<T> result, Func<Exception> why)
        {
            if (status == AsyncStatus.Canceled) t.TrySetCanceled();
            else if (status == AsyncStatus.Error) t.TrySetException(why());
            else
            {
                try { t.TrySetResult(result()); }
                catch (Exception e) { t.TrySetException(e); }
            }
        }

        // ---------- Weniger Verzoegerung ----------

        // Der Player haelt drei Abschnitte Abstand zum neuesten Bild, bei Home Assistant sind das bis zu 18 Sekunden.
        // Die Liste nennt aber auch Teilstuecke von je einer Sekunde. Daraus wird hier eine Liste mit kurzen Abschnitten.
        class ShortSegments : IHttpFilter
        {
            class Part { public string Uri; public string Seconds; public bool Break; }

            readonly HttpBaseProtocolFilter inner = new HttpBaseProtocolFilter();
            readonly List<Part> parts = new List<Part>();       // nur die letzten acht
            HashSet<string> seen = new HashSet<string>();       // Teilstuecke der vorigen Liste; was daraus verschwindet, kommt nicht wieder
            int gone, goneBreaks;                               // schon entfernte Teilstuecke und Unterbrechungen

            public ShortSegments()
            {
                inner.CacheControl.ReadBehavior = HttpCacheReadBehavior.NoCache;
                inner.CacheControl.WriteBehavior = HttpCacheWriteBehavior.NoCache;
            }

            public void Dispose() { inner.Dispose(); }

            public IAsyncOperationWithProgress<HttpResponseMessage, HttpProgress> SendRequestAsync(HttpRequestMessage request)
            {
                return (IAsyncOperationWithProgress<HttpResponseMessage, HttpProgress>)(object)AsyncInfo.Run<HttpResponseMessage, HttpProgress>(async (ct, progress) =>
                {
                    HttpResponseMessage r = await Wait(inner.SendRequestAsync(request), ct).ConfigureAwait(false);
                    if (!r.IsSuccessStatusCode || !request.RequestUri.AbsolutePath.EndsWith("/playlist.m3u8", StringComparison.Ordinal)) return r;
                    string text = await Wait(r.Content.ReadAsStringAsync(), ct).ConfigureAwait(false);
                    string mine;
                    lock (parts) mine = Rewrite(text);
                    return new HttpResponseMessage(HttpStatusCode.Ok)
                    {
                        RequestMessage = request,
                        Content = new HttpStringContent(mine, Windows.Storage.Streams.UnicodeEncoding.Utf8, "application/vnd.apple.mpegurl")
                    };
                });
            }

            string Rewrite(string text)
            {
                string map = null;
                double longest = 0;
                bool cut = false;
                var now = new HashSet<string>();
                foreach (string line in text.Split('\n').Select(l => l.Trim()))
                {
                    if (line.StartsWith("#EXT-X-MAP:", StringComparison.Ordinal)) map = line;
                    if (line == "#EXT-X-DISCONTINUITY") cut = true;
                    if (!line.StartsWith("#EXT-X-PART:", StringComparison.Ordinal)) continue;
                    Match d = Regex.Match(line, @"DURATION=([\d.]+)"), u = Regex.Match(line, "URI=\"([^\"]+)\"");
                    if (!d.Success || !u.Success) continue;
                    longest = Math.Max(longest, double.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture));
                    now.Add(u.Groups[1].Value);
                    if (!seen.Contains(u.Groups[1].Value)) parts.Add(new Part { Uri = u.Groups[1].Value, Seconds = d.Groups[1].Value, Break = cut });
                    cut = false;
                }
                if (now.Count > 0) seen = now;
                if (parts.Count < 4 || longest == 0) return text;  // Server ohne Teilstuecke oder Video gerade erst gestartet
                int old = Math.Max(0, parts.Count - 8);
                gone += old;
                goneBreaks += parts.Take(old).Count(p => p.Break);
                parts.RemoveRange(0, old);
                var b = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:6\n");
                b.Append("#EXT-X-TARGETDURATION:").Append((int)Math.Ceiling(longest)).Append('\n');
                b.Append("#EXT-X-MEDIA-SEQUENCE:").Append(gone).Append('\n');
                b.Append("#EXT-X-DISCONTINUITY-SEQUENCE:").Append(goneBreaks).Append('\n');
                if (map != null) b.Append(map).Append('\n');
                foreach (Part p in parts)
                {
                    if (p.Break) b.Append("#EXT-X-DISCONTINUITY\n");
                    b.Append("#EXTINF:").Append(p.Seconds).Append(",\n").Append(p.Uri).Append('\n');
                }
                return b.ToString();
            }
        }

        // ---------- Bild aus der Grafikkarte holen ----------

        class VideoFrame : IDisposable
        {
            public readonly int Width, Height;
            public readonly IDirect3DSurface Surface;
            IntPtr device, context, target, staging;

            public VideoFrame(int w, int h)
            {
                Width = w;
                Height = h;
                try
                {
                    int level;
                    // BGRA_SUPPORT | VIDEO_SUPPORT; ohne passende Grafikkarte rechnet Windows selbst (WARP)
                    if (D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, 0x820, IntPtr.Zero, 0, 7, out device, out level, out context) < 0)
                        Check(D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out device, out level, out context));
                    target = Texture(0, 0x28, 0);          // DEFAULT, RENDER_TARGET | SHADER_RESOURCE
                    staging = Texture(3, 0, 0x20000);      // STAGING, CPU_ACCESS_READ
                    IntPtr dxgi, surface;
                    Guid id = new Guid("cafcb56c-6ac3-4889-bf47-9e23bbd260ec");  // IDXGISurface
                    Check(Marshal.QueryInterface(target, ref id, out dxgi));
                    int hr = CreateDirect3D11SurfaceFromDXGISurface(dxgi, out surface);
                    Marshal.Release(dxgi);
                    Check(hr);
                    Surface = (IDirect3DSurface)Marshal.GetObjectForIUnknown(surface);
                    Marshal.Release(surface);
                }
                catch (Exception) { Dispose(); throw; }
            }

            IntPtr Texture(uint usage, uint bind, uint cpu)
            {
                var d = new[] { (uint)Width, (uint)Height, 1u, 1u, 87u, 1u, 0u, usage, bind, cpu, 0u };  // D3D11_TEXTURE2D_DESC, 87 = B8G8R8A8
                IntPtr t;
                Check(Method<CreateTexture2D>(device, 5)(device, d, IntPtr.Zero, out t));
                return t;
            }

            public void Read(byte[] to)
            {
                Method<CopyResource>(context, 47)(context, staging, target);
                Mapped m;
                Check(Method<Map>(context, 14)(context, staging, 0, 1, 0, out m));
                try { for (int y = 0; y < Height; y++) Marshal.Copy(m.Data + y * m.RowPitch, to, y * Width * 4, Width * 4); }
                finally { Method<Unmap>(context, 15)(context, staging, 0); }
            }

            public void Dispose()
            {
                if (Surface != null) Surface.Dispose();
                foreach (IntPtr p in new[] { staging, target, context, device }) if (p != IntPtr.Zero) Marshal.Release(p);
                staging = target = context = device = IntPtr.Zero;
            }

            static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }

            // Direct3D hat keine .NET-Schnittstelle: Methode ueber ihren Platz in der COM-Tabelle aufrufen
            static T Method<T>(IntPtr o, int slot)
            {
                return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * IntPtr.Size), typeof(T));
            }

            [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr Data; public int RowPitch, DepthPitch; }
            delegate int CreateTexture2D(IntPtr self, [In] uint[] desc, IntPtr data, out IntPtr texture);
            delegate void CopyResource(IntPtr self, IntPtr to, IntPtr from);
            delegate int Map(IntPtr self, IntPtr resource, uint sub, int type, uint flags, out Mapped m);
            delegate void Unmap(IntPtr self, IntPtr resource, uint sub);

            [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr software, uint flags, IntPtr levels, uint count, uint sdk, out IntPtr device, out int level, out IntPtr context);
            [DllImport("d3d11.dll")] static extern int CreateDirect3D11SurfaceFromDXGISurface(IntPtr dxgi, out IntPtr surface);
        }
    }
}
