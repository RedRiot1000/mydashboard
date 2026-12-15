using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace MyDashboard.RegieApp
{
    /// <summary>
    /// Copie en direct d'une fenêtre (les aperçus de la barre des tâches de Windows) dessinée dans la fenêtre de la Régie.
    /// La fenêtre de Discord reste ouverte, cachée : seule son image, rognée, apparaît dans le widget.
    /// Rien n'est lu dans Discord : c'est Windows qui recopie l'image.
    /// </summary>
    public class StreamMirror
    {
        /// <summary>« Part » distingue plusieurs morceaux d'une même fenêtre ; « Crop » remplace le rognage général pour ce morceau.</summary>
        public class Item { public IntPtr Source; public StreamTiler.RECT Cell; public string Part = ""; public int[] Crop; public string Key { get { return Source.ToInt64() + "/" + Part; } } }

        readonly Dictionary<string, IntPtr> thumbs = new Dictionary<string, IntPtr>();   // morceau de fenêtre copié -> copie
        IntPtr dest;

        public int Count { get { return thumbs.Count; } }

        /// <summary>« haut,bas,gauche,droite » en pixels ; tout ce qui est illisible vaut 0.</summary>
        public static int[] ParseCrop(string text)
        {
            var res = new int[4];
            var parts = (text ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < 4 && i < parts.Length; i++)
            {
                int v; if (int.TryParse(parts[i], out v)) res[i] = Math.Max(0, Math.Min(2000, v));
            }
            return res;
        }

        public static string CropText(int[] c) { return c[0] + "," + c[1] + "," + c[2] + "," + c[3]; }

        /// <summary>
        /// La partie de la fenêtre à copier (rognée) et l'endroit où la dessiner : la plus grande image qui tient dans la case
        /// sans être déformée, centrée. Un rognage qui ne laisse presque rien est ignoré.
        /// </summary>
        public static void Fit(int srcW, int srcH, int[] crop, StreamTiler.RECT cell, out StreamTiler.RECT src, out StreamTiler.RECT dst)
        {
            int top = crop[0], bottom = crop[1], left = crop[2], right = crop[3];
            if (srcW - left - right < 32 || srcH - top - bottom < 32) { top = bottom = left = right = 0; }
            src = new StreamTiler.RECT { Left = left, Top = top, Right = Math.Max(left + 1, srcW - right), Bottom = Math.Max(top + 1, srcH - bottom) };
            double scale = Math.Min(cell.Width / (double)src.Width, cell.Height / (double)src.Height);
            int w = Math.Max(1, (int)Math.Round(src.Width * scale)), h = Math.Max(1, (int)Math.Round(src.Height * scale));
            int x = cell.Left + (cell.Width - w) / 2, y = cell.Top + (cell.Height - h) / 2;
            dst = new StreamTiler.RECT { Left = x, Top = y, Right = x + w, Bottom = y + h };
        }

        /// <summary>
        /// Met les copies à jour. Les cases sont en pixels d'écran ; (originX, originY) est le coin de la fenêtre de la Régie.
        /// Renvoie faux si Windows refuse une copie : l'appelant revient alors à la fenêtre collée.
        /// </summary>
        public bool Sync(IntPtr window, List<Item> items, int originX, int originY, int[] crop, bool visible, StreamTiler.RECT hole)
        {
            if (window != dest) { Clear(); dest = window; }
            foreach (var gone in thumbs.Keys.Where(k => !items.Any(i => i.Key == k)).ToList()) Remove(gone);
            foreach (var it in items)
            {
                IntPtr t;
                if (!thumbs.TryGetValue(it.Key, out t))
                {
                    if (DwmRegisterThumbnail(dest, it.Source, out t) != 0 || t == IntPtr.Zero) return false;
                    thumbs[it.Key] = t;
                }
                StreamTiler.RECT client; GetClientRect(it.Source, out client);
                StreamTiler.RECT src, dst;
                Fit(Math.Max(1, client.Width), Math.Max(1, client.Height), it.Crop ?? crop, it.Cell, out src, out dst);
                bool shown = visible && Avoid(ref src, ref dst, hole);
                var p = new Props
                {
                    Flags = 0x1 /*destination*/ | 0x2 /*source*/ | 0x4 /*opacité*/ | 0x8 /*visible*/ | 0x10 /*sans la bordure*/,
                    Dest = new StreamTiler.RECT { Left = dst.Left - originX, Top = dst.Top - originY, Right = dst.Right - originX, Bottom = dst.Bottom - originY },
                    Source = src, Opacity = 255, Visible = shown ? 1 : 0, ClientOnly = 1
                };
                if (DwmUpdateThumbnailProperties(t, ref p) != 0) { Remove(it.Key); return false; }
            }
            return true;
        }

        /// <summary>
        /// Windows dessine la copie par-dessus tout ce que la Régie affiche. Pour qu'une notification (« hole ») reste lisible, l'image est coupée
        /// à son bord, du côté où il en reste le plus, sans changer d'échelle. Rend faux s'il ne reste presque rien.
        /// </summary>
        public static bool Avoid(ref StreamTiler.RECT src, ref StreamTiler.RECT dst, StreamTiler.RECT hole)
        {
            if (hole.Width <= 0 || hole.Height <= 0 || hole.Left >= dst.Right || hole.Right <= dst.Left || hole.Top >= dst.Bottom || hole.Bottom <= dst.Top) return true;
            var keep = new[]
            {
                new StreamTiler.RECT { Left = dst.Left, Top = dst.Top, Right = dst.Right, Bottom = hole.Top },
                new StreamTiler.RECT { Left = dst.Left, Top = hole.Bottom, Right = dst.Right, Bottom = dst.Bottom },
                new StreamTiler.RECT { Left = dst.Left, Top = dst.Top, Right = hole.Left, Bottom = dst.Bottom },
                new StreamTiler.RECT { Left = hole.Right, Top = dst.Top, Right = dst.Right, Bottom = dst.Bottom },
            }.Where(r => r.Width >= 40 && r.Height >= 40).OrderByDescending(r => (long)r.Width * r.Height).ToList();
            if (keep.Count == 0) return false;
            var k = keep[0];
            double sx = src.Width / (double)dst.Width, sy = src.Height / (double)dst.Height;
            src = new StreamTiler.RECT
            {
                Left = src.Left + (int)Math.Round((k.Left - dst.Left) * sx), Top = src.Top + (int)Math.Round((k.Top - dst.Top) * sy),
                Right = src.Right - (int)Math.Round((dst.Right - k.Right) * sx), Bottom = src.Bottom - (int)Math.Round((dst.Bottom - k.Bottom) * sy)
            };
            dst = k;
            return true;
        }

        void Remove(string source)
        {
            IntPtr t;
            if (thumbs.TryGetValue(source, out t)) { try { DwmUnregisterThumbnail(t); } catch { } thumbs.Remove(source); }
        }

        public static void ClientSize(IntPtr h, out int w, out int height) { StreamTiler.RECT r; GetClientRect(h, out r); w = r.Width; height = r.Height; }

        public void Clear()
        {
            foreach (var k in thumbs.Keys.ToList()) Remove(k);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Props
        {
            public uint Flags;
            public StreamTiler.RECT Dest, Source;
            public byte Opacity;
            public int Visible, ClientOnly;
        }

        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref Props props);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out StreamTiler.RECT r);
    }
}
