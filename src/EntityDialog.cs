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
        readonly TextBox search = new TextBox();
        readonly StackPanel results = new StackPanel();
        List<KeyValuePair<string, EntityState>> all;
        public string Entity, EntityName;

        public EntityDialog(Window owner, string title, string[] domains)
        {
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
            AutomationProperties.SetName(search, "Suche");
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
            Note("Lade …");
            string err = null;
            try { all = (await App.Me.Client.GetAll()).Where(k => domains.Contains(k.Key.Split('.')[0])).ToList(); }
            catch (Exception e) { err = e.Message; }
            if (err != null) Note("Nicht möglich: " + err);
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
            string[] words = q.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var hits = all.Where(k => words.All(w => k.Key.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    (k.Value.A("friendly_name") ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderBy(k => k.Value.State == "unavailable").ThenBy(k => k.Value.A("friendly_name") ?? k.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (hits.Count == 0) { Note("Keine passende Entität gefunden."); return; }
            results.Children.Clear();
            foreach (var h in hits.Take(50))
            {
                string id = h.Key, name = h.Value.A("friendly_name") ?? h.Key;
                var t = new StackPanel();
                t.Children.Add(App.Text(name, 14, "Fg"));
                t.Children.Add(App.Text(id, 12, "Dim"));
                var b = new Button { Content = t, HorizontalContentAlignment = HorizontalAlignment.Stretch };
                b.SetResourceReference(StyleProperty, "Quiet");
                AutomationProperties.SetName(b, name);
                b.Click += delegate { Entity = id; EntityName = name; DialogResult = true; };
                results.Children.Add(b);
            }
        }
    }
}
