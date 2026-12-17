using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MyDashboard
{
    /// <summary>Outil de travail : liste les onglets, boutons et titres de chaque page (pour écrire le catalogue de la recherche).</summary>
    public static class SearchDump
    {
        public static void Run(Shell shell, string file)
        {
            var sb = new StringBuilder();
            foreach (var m in shell.AllModules)
            {
                sb.AppendLine("=== " + m.Id + " · " + m.Title);
                try
                {
                    shell.Navigate(m.Id);
                    var v = m.View;
                    v.Measure(new Size(1000, 800)); v.Arrange(new Rect(0, 0, 1000, 800)); v.UpdateLayout();
                    Walk(v, sb, 0);
                }
                catch (Exception ex) { sb.AppendLine("  ERREUR " + ex.Message); }
            }
            File.WriteAllText(file, sb.ToString(), new UTF8Encoding(true));
        }

        static void Walk(DependencyObject d, StringBuilder sb, int depth)
        {
            if (depth > 80) return;
            var tb = d as ToggleButton;
            var bb = d as ButtonBase;
            var t = d as TextBlock;
            if (tb != null) sb.AppendLine("  [onglet/interrupteur] " + Words(tb));
            else if (bb != null) sb.AppendLine("  [bouton] " + Words(bb));
            else if (t != null && t.FontSize >= 15 && !string.IsNullOrWhiteSpace(t.Text) && t.Text.Length < 60) sb.AppendLine("  [titre " + t.FontSize + "] " + t.Text);
            if (bb != null) return;
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i), sb, depth + 1);
            if (n == 0) foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Walk(c, sb, depth + 1);
        }

        public static string Words(DependencyObject d)
        {
            var c = d as ContentControl;
            if (c != null && c.Content is string) return (string)c.Content;
            var sb = new StringBuilder();
            Collect(d, sb);
            return sb.ToString().Trim();
        }

        static void Collect(DependencyObject d, StringBuilder sb)
        {
            var t = d as TextBlock;
            if (t != null && t.FontFamily.Source.IndexOf("Fluent", StringComparison.OrdinalIgnoreCase) < 0 && t.FontFamily.Source.IndexOf("MDL2", StringComparison.OrdinalIgnoreCase) < 0) { sb.Append(t.Text).Append(' '); return; }
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Collect(VisualTreeHelper.GetChild(d, i), sb);
            if (n == 0) foreach (var c in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) Collect(c, sb);
        }
    }
}
