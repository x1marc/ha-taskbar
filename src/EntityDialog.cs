using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace HaTaskbar
{
    // Auswahl einer einzelnen Entitaet aus bestimmten Bereichen (z. B. nur Schaltbares)
    public class EntityDialog : Window
    {
        readonly string[] domains;
        readonly Func<EntityState, bool> fits;
        readonly TextBox search = new TextBox();
        readonly StackPanel results = new StackPanel();
        List<KeyValuePair<string, EntityState>> all;
        public string Entity, EntityName;

        public EntityDialog(Window owner, string title, string[] domains, Func<EntityState, bool> fits = null)
        {
            this.fits = fits;
            this.domains = domains;
            Owner = owner;
            Title = title;
            Width = 520; Height = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            FontFamily = App.Ui; FontSize = 14;
            UseLayoutRounding = true;
            SetResourceReference(BackgroundProperty, "Bg");
            SetResourceReference(ForegroundProperty, "Fg");
            SourceInitialized += delegate { App.DarkTitle(this); };
            AutomationProperties.SetName(search, L.T("Suche"));
            var d = new DockPanel { Margin = new Thickness(16) };
            search.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(search, Dock.Top);
            d.Children.Add(search);
            d.Children.Add(new ScrollViewer { Content = results, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Content = d;
            search.TextChanged += delegate { Show(search.Text); };
            PreviewKeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Escape) Close(); };
            Loaded += delegate { search.Focus(); Load(); };
        }

        async void Load()
        {
            Note(L.T("Lade …"));
            string err = null;
            try { all = (await App.Me.Hub.GetAll()).Where(k => domains.Contains(k.Key.Split('.')[0]) && (fits == null || fits(k.Value))).ToList(); }
            catch (Exception e) { err = e.Message; }
            if (err != null) Note(L.T("Nicht möglich: ") + err);
            else Show(search.Text);
        }

        void Note(string s)
        {
            results.Children.Clear();
            TextBlock t = App.Text(s, 13, "Dim");
            t.Margin = new Thickness(8);
            t.TextWrapping = TextWrapping.Wrap;
            results.Children.Add(t);
        }

        void Show(string q)
        {
            if (all == null) return;
            var hits = Search(all, q).OrderBy(k => k.Value.State == "unavailable").ThenBy(k => NameOf(k.Key, k.Value), StringComparer.CurrentCultureIgnoreCase).ToList();
            if (hits.Count == 0) { Note(L.T("Keine passende Entität gefunden.")); return; }
            results.Children.Clear();
            foreach (var h in hits.Take(50))
            {
                string id = h.Key, name = NameOf(id, h.Value);
                results.Children.Add(Hit(id, name, name, null, delegate { Entity = id; EntityName = name; DialogResult = true; }));
            }
        }

        // ---------- Auch fuer die Suche in den Einstellungen ----------

        public static string NameOf(string id, EntityState s) { return s.A("friendly_name") ?? Hub.Plain(id); }

        // Jedes Wort muss im Namen, in der Entitaets-ID oder im Namen des Systems vorkommen
        public static IEnumerable<KeyValuePair<string, EntityState>> Search(List<KeyValuePair<string, EntityState>> all, string q)
        {
            string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return all.Where(k => words.All(w => App.Me.Hub.Label(k.Key).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (k.Value.A("friendly_name") ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }

        // full: Name fuer die Sprachausgabe, right: steht rechts, darf fehlen
        public static Button Hit(string id, string name, string full, UIElement right, Action click)
        {
            var d = new DockPanel();
            if (right != null)
            {
                DockPanel.SetDock(right, Dock.Right);
                d.Children.Add(right);
            }
            var t = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
            t.Children.Add(App.Text(name, 14, "Fg"));
            t.Children.Add(App.Text(App.Me.Hub.Label(id), 12, "Dim"));
            d.Children.Add(t);
            var b = new Button { Content = d, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            b.SetResourceReference(StyleProperty, "Quiet");
            AutomationProperties.SetName(b, full);
            b.Click += delegate { click(); };
            return b;
        }
    }
}
