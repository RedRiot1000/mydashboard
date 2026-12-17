using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>
    /// Une page de MyDashboard (un ancien logiciel devenu module).
    /// La vue n'est construite qu'à la première visite.
    /// </summary>
    public abstract class Module
    {
        public abstract string Id { get; }
        public abstract string Title { get; }
        public abstract string Blurb { get; }      // une phrase pour l'accueil
        public abstract string Glyph { get; }      // icône Segoe Fluent / MDL2
        public abstract Color[] Colors { get; }    // 3 couleurs du dégradé d'accent

        /// <summary>
        /// Une ligne d'état pour la tuile de l'accueil (« 5 liens actifs »…), ou null.
        /// Appelée hors du fil de l'interface : lire des fichiers ou des champs simples, jamais l'interface.
        /// </summary>
        public virtual HomeStatus GetHomeStatus() { return null; }

        /// <summary>true = page masquée tant qu'on ne l'active pas dans Réglages.</summary>
        public virtual bool HiddenByDefault { get { return false; } }

        /// <summary>false = pas encore porté : la page affiche « Bientôt ».</summary>
        public virtual bool Ready { get { return true; } }

        /// <summary>true pendant un travail qu'il ne faut pas couper (envoi, analyse…).</summary>
        public virtual bool Busy { get { return false; } }
        public virtual string BusyText { get { return "Un travail est en cours dans « " + Title + " »."; } }

        /// <summary>Arrête proprement le travail en cours (fermeture du logiciel).</summary>
        public virtual void Cancel() { }
        /// <summary>Ce qui occupe le module reprend tout seul après une relance (suivi d'une partie…) : la mise à jour n'a pas à attendre.</summary>
        public virtual bool ResumesAfterRestart { get { return false; } }
        /// <summary>Appelé au démarrage qui suit une relance, pour un module qui était occupé et qui reprend tout seul.</summary>
        public virtual void Resume() { }

        /// <summary>Fichiers reçus depuis l'explorateur (menu Envoyer vers, glisser sur l'icône…).</summary>
        public virtual bool AcceptsFiles { get { return false; } }
        public virtual void ReceiveFiles(IList<string> paths) { }

        FrameworkElement view;
        public FrameworkElement View
        {
            get { if (view == null) view = Build(); return view; }
        }
        public bool Built { get { return view != null; } }
        protected abstract FrameworkElement Build();

        public virtual void OnShown() { }
        /// <summary>Rendus de vérification : onglet affiché dans la page (si elle en a).</summary>
        public virtual void SelectTab(int i) { }
        public virtual void OnHidden() { }
        /// <summary>Page désactivée dans Réglages : arrêter ce qui tourne en fond.</summary>
        public virtual void OnDisabled() { }
        /// <summary>Page réactivée dans Réglages.</summary>
        public virtual void OnEnabled() { }
    }

    /// <summary>État affiché sur la tuile d'un outil à l'accueil.</summary>
    public class HomeStatus
    {
        public enum Tone { Neutral, Good, Warn, Live }
        public string Text;
        public Tone Kind;
        public HomeStatus(string text, Tone kind) { Text = text; Kind = kind; }
    }

    /// <summary>Module pas encore porté.</summary>
    public class ComingSoon : Module
    {
        readonly string id, title, blurb, glyph; readonly Color[] colors;
        public ComingSoon(string id, string title, string blurb, string glyph, Color[] colors)
        { this.id = id; this.title = title; this.blurb = blurb; this.glyph = glyph; this.colors = colors; }

        public override string Id { get { return id; } }
        public override string Title { get { return title; } }
        public override string Blurb { get { return blurb; } }
        public override string Glyph { get { return glyph; } }
        public override Color[] Colors { get { return colors; } }
        public override bool Ready { get { return false; } }

        protected override FrameworkElement Build()
        {
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 440 };
            var tile = Ui.GlyphTile(glyph, 88, 34, 26, colors);
            tile.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(tile);
            sp.Children.Add(Ui.Text(title, 24, FontWeights.Bold, "Text", new Thickness(0, 22, 0, 6), TextAlignment.Center));
            sp.Children.Add(Ui.Text(blurb, 13.5, FontWeights.Normal, "SubText", new Thickness(0, 0, 0, 18), TextAlignment.Center));
            var pill = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 7, 14, 8), HorizontalAlignment = HorizontalAlignment.Center };
            pill.SetResourceReference(Border.BackgroundProperty, "AccentSoft");
            pill.Child = Ui.Text("Arrive dans une prochaine version", 12.5, FontWeights.SemiBold, null, new Thickness(0), TextAlignment.Center);
            ((TextBlock)pill.Child).Foreground = Brushes.White;
            sp.Children.Add(pill);
            return new Grid { Children = { sp } };
        }
    }

    public static class Modules
    {
        public static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

        /// <summary>Rouge d'une pastille en alerte : il ne suit jamais le style visuel.</summary>
        public static readonly Color[] Alarm = { C("#DC2626"), C("#EF4444"), C("#F87171") };
        public static readonly Color[] Brand = { C("#3B82F6"), C("#6366F1"), C("#A855F7") };

        /// <summary>L'ordre ici est l'ordre de la barre latérale.</summary>
        public static List<Module> CreateAll()
        {
            return new List<Module>
            {
                new HomeModule(),
                new ColisApp.ColisModule(),
                new MasqueApp.MasqueModule(),
                new CoffreApp.CoffreModule(),
                new DisqueApp.DisqueModule(),
                new SanteApp.SanteModule(),
                new FormatageApp.FormatageModule(),
                new FichiersApp.FichiersModule(),
                new NotesApp.NotesModule(),
                new SystemeApp.SystemeModule(),
                new VeilleApp.VeilleModule(),
                new CaptureApp.CaptureModule(),
                new PcAJourApp.PcAJourModule(),
                new MonPcApp.MonPcModule(),
                new BatteriesApp.BatteriesModule(),
                new TraficApp.TraficModule(),
                new ServeursApp.ServeursModule(),
                new GarageApp.GarageModule(),
                new RegieApp.RegieModule(),
                new AutomateApp.AutomateModule(),
                new RustDiagApp.RustDiagModule(),
                new SuggestionsApp.SuggestionsModule(),
            };
        }
    }
}
