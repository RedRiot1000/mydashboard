using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MyDashboard.RegieApp
{
    /// <summary>Place d'un bloc du tableau : colonne (0 = gauche, 1 = droite), caché ou non, grand ou non.</summary>
    public class BlockPlace
    {
        public string Id = "";
        public int Col;                // ancienne disposition en colonnes (0 gauche, 1 droite) : sert à reprendre les réglages d'avant
        public bool Hidden, Big;
        public int X, Y, W, H;         // place sur la grille, en cases (W = 0 : pas encore placé)
        public Dictionary<string, string> Opt = new Dictionary<string, string>();   // réglages de cet exemplaire (widgets « genre#n »)
    }

    /// <summary>Préréglage de volume : général, volume par appli (clé = nom du programme), applis coupées, et volume des autres.</summary>
    public class VolPreset
    {
        public string Name = "";
        public double Master = -1;      // -1 = ne pas toucher
        public double Others = -1;      // volume des applis absentes du préréglage ; -1 = ne pas toucher
        public Dictionary<string, double> Apps = new Dictionary<string, double>();
        public List<string> Muted = new List<string>();
    }

    /// <summary>Les blocs du tableau, leur ordre et leur colonne. Rien d'affiché ici : seulement des règles, testées par --regie-test.</summary>
    public static class Blocks
    {
        public const string Vocal = "vocal", Partie = "partie", Serveurs = "serveurs", Streams = "streams",
                            Actions = "actions", Volume = "volume", Minuteur = "minuteur", Alertes = "alertes",
                            Musique = "musique", Messages = "messages", Dispos = "dispos";

        /// <summary>Ordre d'origine. Streams est toujours au centre et Alertes toujours en bas : ils se cachent mais ne se déplacent pas.</summary>
        public static readonly string[] All = { Vocal, Partie, Serveurs, Messages, Streams, Actions, Volume, Minuteur, Musique, Dispos, Alertes };

        /// <summary>Le genre d'un bloc : « act » pour « act#3 », l'identifiant lui-même pour les blocs d'origine.</summary>
        public static string KindOf(string id) { int k = (id ?? "").IndexOf('#'); return k > 0 ? id.Substring(0, k) : id ?? ""; }
        public static bool IsWidget(string id) { return (id ?? "").IndexOf('#') > 0 && Widgets.Def(KindOf(id)) != null; }
        public static string TitleOf(BlockPlace b) { return b == null ? "" : IsWidget(b.Id) ? Widgets.Title(b) : Title(b.Id); }

        public static string Title(string id)
        {
            if (IsWidget(id)) return Widgets.Def(KindOf(id)).Title;
            switch (id)
            {
                case Vocal: return "En vocal";
                case Partie: return "Partie en cours";
                case Serveurs: return "Mes serveurs";
                case Streams: return "Partages d'écran (streams)";
                case Actions: return "Actions";
                case Volume: return "Volume";
                case Minuteur: return "Horloge et minuteur";
                case Alertes: return "Alertes";
                case Musique: return "Musique";
                case Messages: return "Messages Discord";
                case Dispos: return "Dispositions";
            }
            return id;
        }

        public const int Cols = 24, Rows = 24, MinW = 1, MinH = 2;

        /// <summary>Les alertes restent une bande en bas ; tous les autres blocs se placent sur la grille.</summary>
        public static bool OnGrid(string id) { return id != Alertes; }
        static int DefaultCol(string id) { return id == Actions || id == Volume || id == Minuteur || id == Musique ? 1 : 0; }

        /// <summary>Place et taille d'origine : x, y, largeur, hauteur.</summary>
        static int[] DefaultRect(string id, bool game)
        {
            if (IsWidget(id)) { var d = Widgets.Def(KindOf(id)); return new[] { 0, 0, d.W, d.H }; }
            var r = Rect12(id, game);
            return new[] { r[0] * 2, r[1] * 2, r[2] * 2, r[3] * 2 };
        }

        /// <summary>Places d'origine, écrites sur l'ancienne grille de 12 (doublées pour la grille de 24).</summary>
        static int[] Rect12(string id, bool game)
        {
            if (game)
                switch (id)
                {
                    case Vocal: return new[] { 0, 0, 3, 6 };
                    case Partie: return new[] { 0, 6, 3, 6 };
                    case Volume: return new[] { 8, 3, 4, 6 };
                    case Musique: return new[] { 8, 9, 4, 3 };
                }
            switch (id)
            {
                case Vocal: return new[] { 0, 0, 3, 4 };
                case Partie: return new[] { 0, 4, 3, 4 };
                case Serveurs: return new[] { 0, 8, 3, 4 };
                case Streams: return new[] { 3, 0, 5, 12 };
                case Actions: return new[] { 8, 0, 4, 3 };
                case Volume: return new[] { 8, 3, 4, 4 };
                case Minuteur: return new[] { 8, 7, 4, 3 };
                case Musique: return new[] { 8, 10, 4, 2 };
                case Messages: return new[] { 3, 8, 5, 4 };
                case Dispos: return new[] { 0, 0, 3, 2 };
            }
            return new[] { 0, 0, 3, 3 };
        }

        static void SetRect(BlockPlace b, int[] r) { b.X = r[0]; b.Y = r[1]; b.W = r[2]; b.H = r[3]; }
        static bool Valid(BlockPlace b) { return b.W >= MinW && b.H >= MinH && b.X >= 0 && b.Y >= 0 && b.X + b.W <= Cols && b.Y + b.H <= Rows; }
        static bool Hit(BlockPlace a, int x, int y, int w, int h) { return a.X < x + w && x < a.X + a.W && a.Y < y + h && y < a.Y + a.H; }

        /// <summary>Un décor qui peut passer derrière les widgets. Un cadre y est toujours.</summary>
        public static bool Decor(string id) { string k = KindOf(id); return k == Widgets.Forme || k == Widgets.Image || k == Widgets.Texte || k == Widgets.Logo || k == Widgets.Ciel; }

        /// <summary>Posé derrière : il ne prend pas la place des autres et peut être recouvert.</summary>
        public static bool Back(BlockPlace b) { return b != null && (KindOf(b.Id) == Widgets.Cadre || (Decor(b.Id) && Widgets.Get(b, "der") == "1")); }

        static List<BlockPlace> Front(List<BlockPlace> list) { return Placed(list).Where(b => !Back(b)).ToList(); }

        /// <summary>Ce qu'un cadre emmène quand on le déplace : tout ce qui est entièrement dedans.</summary>
        public static List<string> Carried(List<BlockPlace> list, string id)
        {
            var f = Find(list, id);
            if (f == null || f.Hidden || KindOf(id) != Widgets.Cadre || Widgets.Get(f, "mob") == "0") return new List<string>();
            return Placed(list).Where(b => b.Id != id && b.X >= f.X && b.Y >= f.Y && b.X + b.W <= f.X + f.W && b.Y + b.H <= f.Y + f.H).Select(b => b.Id).ToList();
        }

        /// <summary>Le rectangle qui entoure ces blocs, élargi d'une case de chaque côté où c'est vide. Null si aucun n'est sur la grille.</summary>
        public static int[] Around(List<BlockPlace> list, string[] ids)
        {
            var all = Placed(list).Where(b => ids.Contains(b.Id)).ToList();
            if (all.Count == 0) return null;
            int x0 = all.Min(b => b.X), y0 = all.Min(b => b.Y), x1 = all.Max(b => b.X + b.W), y1 = all.Max(b => b.Y + b.H);
            Func<int, int, int, int, bool> empty = (x, y, w, h) => x >= 0 && y >= 0 && x + w <= Cols && y + h <= Rows && !Front(list).Any(o => Hit(o, x, y, w, h));
            if (empty(x0, y0 - 1, x1 - x0, 1)) y0--;
            if (empty(x0, y1, x1 - x0, 1)) y1++;
            if (empty(x0 - 1, y0, 1, y1 - y0)) x0--;
            if (empty(x1, y0, 1, y1 - y0)) x1++;
            return new[] { x0, y0, x1 - x0, Math.Max(MinH, y1 - y0) };
        }

        /// <summary>Les blocs affichés sur la grille.</summary>
        public static List<BlockPlace> Placed(List<BlockPlace> list) { return list.Where(b => OnGrid(b.Id) && !b.Hidden && b.W > 0).ToList(); }

        public static string Text(List<BlockPlace> list)
        {
            return string.Join(" ", Placed(list).OrderBy(b => b.X).ThenBy(b => b.Y).Select(b => b.Id + ":" + b.X + "," + b.Y + "," + b.W + "," + b.H));
        }

        /// <summary>Vrai si deux blocs affichés se chevauchent ou si l'un sort de la grille (ne doit jamais arriver).</summary>
        public static bool Broken(List<BlockPlace> list)
        {
            var p = Placed(list);
            var q = Front(list);
            return p.Any(b => !Valid(b)) || q.Any(a => q.Any(b => a != b && Hit(a, b.X, b.Y, b.W, b.H)));
        }

        /// <summary>La place est-elle dans la grille et libre (sans compter le bloc « except ») ?</summary>
        public static bool Free(List<BlockPlace> list, int x, int y, int w, int h, string except)
        {
            if (w < MinW || h < MinH || x < 0 || y < 0 || x + w > Cols || y + h > Rows) return false;
            return (except != null && Back(Find(list, except))) || !Front(list).Any(o => o.Id != except && Hit(o, x, y, w, h));
        }

        /// <summary>Cherche une place libre pour le bloc, à sa taille puis de plus en plus petit. Faux s'il n'y a plus de place.</summary>
        static bool FindSpot(List<BlockPlace> taken, BlockPlace b)
        {
            if (Back(b)) taken = new List<BlockPlace>();
            var def = DefaultRect(b.Id, false);
            int w = Math.Min(Cols, b.W >= MinW ? b.W : def[2]), h = Math.Min(Rows, b.H >= MinH ? b.H : def[3]);
            var sizes = new List<int[]>();
            for (int hh = h; hh >= MinH; hh--) for (int ww = w; ww >= MinW; ww--) sizes.Add(new[] { ww, hh });
            foreach (var s in sizes.OrderByDescending(z => z[0] * z[1]))
                for (int y = 0; y + s[1] <= Rows; y++)
                    for (int x = 0; x + s[0] <= Cols; x++)
                    {
                        if (taken.Any(o => Hit(o, x, y, s[0], s[1]))) continue;
                        b.X = x; b.Y = y; b.W = s[0]; b.H = s[1];
                        return true;
                    }
            return false;
        }

        /// <summary>Disposition « en jeu » d'origine : l'essentiel pour jouer, le reste caché.</summary>
        public static List<BlockPlace> GameDefault() { return Normalize(null, true); }

        /// <summary>La disposition à afficher : celle « en jeu » pendant une partie si le changement automatique est allumé, sinon celle « au repos ».</summary>
        public static List<BlockPlace> Pick(List<BlockPlace> rest, List<BlockPlace> game, bool auto, bool inGame)
        {
            if (auto && inGame) return game == null || game.Count == 0 ? GameDefault() : Normalize(game);
            return Normalize(rest);
        }

        public static List<BlockPlace> Copy(List<BlockPlace> l)
        {
            return (l ?? new List<BlockPlace>()).Where(b => b != null).Select(b => new BlockPlace { Id = b.Id, Col = b.Col, Hidden = b.Hidden, Big = b.Big, X = b.X, Y = b.Y, W = b.W, H = b.H, Opt = CopyOpt(b.Opt) }).ToList();
        }

        static Dictionary<string, string> CopyOpt(Dictionary<string, string> o) { return o == null ? new Dictionary<string, string>() : new Dictionary<string, string>(o); }

        /// <summary>Ajoute un exemplaire d'un widget (caché, à sa taille d'origine : il reste à le poser). Null au-delà de 60 widgets.</summary>
        public static BlockPlace Add(List<BlockPlace> list, string kind, Dictionary<string, string> opt)
        {
            var d = Widgets.Def(kind);
            if (d == null || list.Count(x => IsWidget(x.Id)) >= 60) return null;
            int n = 1;
            while (list.Any(x => x.Id == kind + "#" + n)) n++;
            var b = new BlockPlace { Id = kind + "#" + n, Hidden = true, W = d.W, H = d.H, Opt = CopyOpt(opt) };
            list.Add(b);
            return b;
        }

        public static void Remove(List<BlockPlace> list, string id) { list.RemoveAll(x => x.Id == id); }

        /// <summary>Une disposition enregistrée sur l'ancienne grille de 12 cases passe sur celle de 24.</summary>
        public static void Upscale(List<BlockPlace> list)
        {
            foreach (var b in list ?? new List<BlockPlace>()) { if (b == null) continue; b.X *= 2; b.Y *= 2; b.W *= 2; b.H *= 2; }
        }

        public static List<BlockPlace> Normalize(List<BlockPlace> saved) { return Normalize(saved, false); }

        /// <summary>
        /// Remet la liste d'aplomb : chaque bloc connu une seule fois, les inconnus retirés, les nouveaux ajoutés,
        /// et aucun bloc affiché hors de la grille ou par-dessus un autre. Une disposition en colonnes (version d'avant) est convertie.
        /// </summary>
        static List<BlockPlace> Normalize(List<BlockPlace> saved, bool game)
        {
            var res = new List<BlockPlace>();
            var seen = new HashSet<string>();
            foreach (var b in saved ?? new List<BlockPlace>())
            {
                if (b == null || b.Id == null) continue;
                bool widget = IsWidget(b.Id);
                if (widget && b.Hidden) continue;   // un widget enlevé du tableau n'existe plus
                if ((!widget && !All.Contains(b.Id)) || !seen.Add(b.Id)) continue;
                res.Add(new BlockPlace { Id = b.Id, Col = b.Col == 1 ? 1 : 0, Hidden = b.Hidden, X = b.X, Y = b.Y, W = b.W, H = b.H, Opt = CopyOpt(b.Opt) });
            }
            bool columns = res.Any(b => !IsWidget(b.Id)) && !res.Any(b => OnGrid(b.Id) && b.W > 0);
            foreach (var id in All)
            {
                if (seen.Contains(id)) continue;
                var nb = new BlockPlace { Id = id, Col = DefaultCol(id), Hidden = id == Messages || id == Dispos || (game && (id == Serveurs || id == Minuteur)) };
                int at = res.FindLastIndex(x => x.Col == nb.Col && x.Id != Streams && x.Id != Alertes && !IsWidget(x.Id));
                res.Insert(at < 0 ? res.Count : at + 1, nb);
            }
            if (columns) FromColumns(res);
            foreach (var b in res.Where(x => OnGrid(x.Id) && x.W <= 0)) SetRect(b, DefaultRect(b.Id, game));
            var ok = new List<BlockPlace>();
            foreach (var b in res)
            {
                if (!OnGrid(b.Id) || b.Hidden) continue;
                if (Back(b)) { if (!Valid(b) && !FindSpot(ok, b)) b.Hidden = true; continue; }
                if ((!Valid(b) || ok.Any(o => Hit(o, b.X, b.Y, b.W, b.H))) && !FindSpot(ok, b)) { b.Hidden = true; continue; }
                ok.Add(b);
            }
            return res;
        }

        /// <summary>Version d'avant (deux colonnes et les streams au centre) : chaque colonne devient une pile de blocs, dans le même ordre.</summary>
        static void FromColumns(List<BlockPlace> list)
        {
            bool left = false, right = false;
            for (int col = 0; col < 2; col++)
            {
                var blocks = list.Where(b => OnGrid(b.Id) && !IsWidget(b.Id) && b.Id != Streams && !b.Hidden && b.Col == col).ToList();
                if (blocks.Count == 0) continue;
                if (col == 0) left = true; else right = true;
                int each = Math.Max(4, Rows / blocks.Count), extra = Rows / blocks.Count >= 4 ? Rows % blocks.Count : 0, y = 0;
                foreach (var b in blocks)
                {
                    int h = each + (extra-- > 0 ? 1 : 0);
                    b.X = col == 0 ? 0 : 16; b.W = col == 0 ? 6 : 8; b.Y = y; b.H = h;   // ce qui dépasse en bas est replacé ensuite
                    y += h;
                }
            }
            var s = Find(list, Streams);
            if (s != null && !s.Hidden) { s.X = left ? 6 : 0; s.Y = 0; s.W = Cols - (left ? 6 : 0) - (right ? 8 : 0); s.H = Rows; }
        }

        public static BlockPlace Find(List<BlockPlace> list, string id) { return list.FirstOrDefault(b => b.Id == id); }
        public static bool Shown(List<BlockPlace> list, string id) { var b = Find(list, id); return b != null && !b.Hidden && (!OnGrid(id) || b.W > 0); }

        /// <summary>Affiche un bloc caché : à sa dernière place si elle est libre, sinon à la première place libre. Faux s'il n'y a plus de place.</summary>
        public static bool Show(List<BlockPlace> list, string id)
        {
            var b = Find(list, id);
            if (b == null) return false;
            if (!OnGrid(id)) { b.Hidden = false; return true; }
            var taken = Back(b) ? new List<BlockPlace>() : Front(list).Where(o => o.Id != id).ToList();
            if (b.W <= 0) SetRect(b, DefaultRect(id, false));
            if ((!Valid(b) || taken.Any(o => Hit(o, b.X, b.Y, b.W, b.H))) && !FindSpot(taken, b)) return false;
            b.Hidden = false;
            return true;
        }

        /// <summary>
        /// Où poser un bloc glissé depuis la palette sur la case (cx, cy) : centré dessus à sa taille si c'est libre,
        /// sinon le coin sur la case, de plus en plus petit. Null s'il n'y a pas la place.
        /// </summary>
        public static int[] FitAt(List<BlockPlace> list, string id, int cx, int cy)
        {
            var b = Find(list, id);
            if (b == null || !OnGrid(id)) return null;
            var def = DefaultRect(id, false);
            int w = Math.Min(Cols, b.W >= MinW ? b.W : def[2]), h = Math.Min(Rows, b.H >= MinH ? b.H : def[3]);
            int x = Math.Max(0, Math.Min(Cols - w, cx - w / 2)), y = Math.Max(0, Math.Min(Rows - h, cy - h / 2));
            if (Free(list, x, y, w, h, id)) return new[] { x, y, w, h };
            cx = Math.Max(0, Math.Min(Cols - MinW, cx)); cy = Math.Max(0, Math.Min(Rows - MinH, cy));
            var sizes = new List<int[]>();
            for (int hh = Math.Min(h, Rows - cy); hh >= MinH; hh--) for (int ww = Math.Min(w, Cols - cx); ww >= MinW; ww--) sizes.Add(new[] { ww, hh });
            foreach (var s in sizes.OrderByDescending(z => z[0] * z[1]))
                if (Free(list, cx, cy, s[0], s[1], id)) return new[] { cx, cy, s[0], s[1] };
            return null;
        }

        /// <summary>Pose un bloc (caché ou non) à une place précise. Refusé si elle n'est pas libre.</summary>
        public static bool PlaceAt(List<BlockPlace> list, string id, int x, int y, int w, int h)
        {
            var b = Find(list, id);
            if (b == null || !OnGrid(id) || !Free(list, x, y, w, h, id)) return false;
            b.X = x; b.Y = y; b.W = w; b.H = h; b.Hidden = false;
            return true;
        }

        /// <summary>Ce que donnerait le bloc lâché en (x, y) : 0 rien, 1 il s'y pose (place libre), 2 il échange sa place avec « other ».</summary>
        public static int DropKind(List<BlockPlace> list, string id, int x, int y, out string other)
        {
            other = null;
            var b = Find(list, id);
            if (b == null || !OnGrid(id) || b.Hidden) return 0;
            x = Math.Max(0, Math.Min(Cols - b.W, x)); y = Math.Max(0, Math.Min(Rows - b.H, y));
            if ((x == b.X && y == b.Y) || Back(b)) return 0;      // un décor posé derrière ne gêne personne : Push s'en charge
            var hits = Front(list).Where(o => o.Id != id && Hit(o, x, y, b.W, b.H)).ToList();
            if (hits.Count == 0) return 1;
            if (hits.Count > 1) return 0;
            other = hits[0].Id;
            return 2;
        }

        /// <summary>Déplace un bloc (les coordonnées hors grille sont ramenées au bord). Sur un autre bloc, les deux échangent place et taille.</summary>
        public static bool MoveTo(List<BlockPlace> list, string id, int x, int y)
        {
            string other;
            int kind = DropKind(list, id, x, y, out other);
            if (kind == 0) return false;
            var b = Find(list, id);
            if (kind == 1) { b.X = Math.Max(0, Math.Min(Cols - b.W, x)); b.Y = Math.Max(0, Math.Min(Rows - b.H, y)); return true; }
            var o = Find(list, other);
            var mine = new[] { b.X, b.Y, b.W, b.H };
            SetRect(b, new[] { o.X, o.Y, o.W, o.H });
            SetRect(o, mine);
            return true;
        }

        /// <summary>
        /// Pose un bloc à cette place et pousse ceux qui gênent vers la place libre la plus proche, sans changer leur taille.
        /// Faux (et rien ne bouge) si l'un d'eux n'a nulle part où aller.
        /// </summary>
        public static bool Push(List<BlockPlace> list, string id, int x, int y, int w, int h)
        {
            var b = Find(list, id);
            if (b == null || !OnGrid(id) || b.Hidden) return false;
            if (w == b.W && h == b.H && Carried(list, id).Count > 0) return MoveMany(list, new[] { id }, x - b.X, y - b.Y);
            return PushAll(list, new List<BlockPlace> { new BlockPlace { Id = id, X = x, Y = y, W = w, H = h } });
        }

        /// <summary>Déplace plusieurs blocs ensemble, en gardant leur place les uns par rapport aux autres ; ceux qui gênent se poussent.</summary>
        public static bool MoveMany(List<BlockPlace> list, IEnumerable<string> ids, int dx, int dy)
        {
            var go = new HashSet<string>(ids);
            foreach (var id in ids) go.UnionWith(Carried(list, id));
            var all = Placed(list).Where(b => go.Contains(b.Id)).ToList();
            if (all.Count == 0) return false;
            dx = Math.Max(-all.Min(b => b.X), Math.Min(Cols - all.Max(b => b.X + b.W), dx));
            dy = Math.Max(-all.Min(b => b.Y), Math.Min(Rows - all.Max(b => b.Y + b.H), dy));
            if (dx == 0 && dy == 0) return false;
            return PushAll(list, all.Select(b => new BlockPlace { Id = b.Id, X = b.X + dx, Y = b.Y + dy, W = b.W, H = b.H }).ToList());
        }

        static bool PushAll(List<BlockPlace> list, List<BlockPlace> placed)
        {
            if (placed.Any(p => !Valid(p))) return false;
            var rest = Front(list).Where(o => !placed.Any(p => p.Id == o.Id)).ToList();
            var solid = placed.Where(p => !Back(Find(list, p.Id))).ToList();
            var hits = rest.Where(o => solid.Any(p => Hit(o, p.X, p.Y, p.W, p.H))).OrderByDescending(o => o.W * o.H).ToList();
            var taken = rest.Where(o => !hits.Contains(o)).Concat(solid).ToList();
            var moved = new List<BlockPlace>(placed);
            foreach (var o in hits)
            {
                BlockPlace best = null; int near = int.MaxValue;
                for (int yy = 0; yy + o.H <= Rows; yy++)
                    for (int xx = 0; xx + o.W <= Cols; xx++)
                    {
                        int far = Math.Abs(xx - o.X) + Math.Abs(yy - o.Y);
                        if (far >= near || taken.Any(t => Hit(t, xx, yy, o.W, o.H))) continue;
                        near = far; best = new BlockPlace { Id = o.Id, X = xx, Y = yy, W = o.W, H = o.H };
                    }
                if (best == null) return false;
                taken.Add(best); moved.Add(best);
            }
            foreach (var m in moved) SetRect(Find(list, m.Id), new[] { m.X, m.Y, m.W, m.H });
            return true;
        }

        /// <summary>Pose plusieurs blocs à ces places ; ceux qui gênent se poussent. Faux (et rien ne bouge) s'ils se chevauchent entre eux ou s'il n'y a plus la place.</summary>
        public static bool PlaceMany(List<BlockPlace> list, List<BlockPlace> placed)
        {
            var solid = placed.Where(p => !Back(Find(list, p.Id))).ToList();
            if (solid.Any(p => solid.Any(q => p != q && Hit(p, q.X, q.Y, q.W, q.H)))) return false;
            return PushAll(list, placed);
        }

        /// <summary>Change la taille d'un bloc (deux cases au moins, sans sortir de la grille). Refusé si un autre bloc est sur le chemin.</summary>
        public static bool Resize(List<BlockPlace> list, string id, int w, int h)
        {
            var b = Find(list, id);
            if (b == null || !OnGrid(id) || b.Hidden) return false;
            w = Math.Max(MinW, Math.Min(Cols - b.X, w)); h = Math.Max(MinH, Math.Min(Rows - b.Y, h));
            if (!Free(list, b.X, b.Y, w, h, id)) return false;
            b.W = w; b.H = h;
            return true;
        }
    }

    /// <summary>Une disposition gardée sous un nom, avant les onglets (reprise par Pages.TakeOver).</summary>
    public class LayoutPreset
    {
        public string Name = "";
        public List<BlockPlace> Blocks = new List<BlockPlace>();
    }

    /// <summary>Dispositions enregistrées.</summary>
    public static class Layouts
    {

        public static string Clean(string name)
        {
            var s = Regex.Replace(name ?? "", @"\s+", " ").Trim();
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }
    }

    /// <summary>Ce que chaque bloc peut afficher ou non (« Personnaliser »).</summary>
    public static class Parts
    {
        public class Def { public string Key, Label; }
        static Def D(string key, string label) { return new Def { Key = key, Label = label }; }

        public static List<Def> For(string block)
        {
            switch (block)
            {
                case Blocks.Vocal: return new List<Def> { D("vocal.boutons", "Boutons micro, casque et « Tous à 100 % »"), D("vocal.bandeau", "Bandeau rouge « micro coupé »") };
                case Blocks.Partie: return new List<Def>
                {
                    D("partie.detail", "Durée de la partie et lags signalés"), D("partie.ping", "Ping Internet"), D("partie.box", "Ping de la box"),
                    D("partie.gpu", "Charge de la carte graphique"), D("partie.gpuc", "Température de la carte graphique"), D("partie.cpuc", "Température du processeur"),
                    D("partie.ram", "Mémoire libre"), D("partie.courbeping", "Courbe du ping"), D("partie.courbetemp", "Courbe de température")
                };
                case Blocks.Actions: return new List<Def> { D("actions.clip", "Clip"), D("actions.capture", "Capture"), D("actions.lag", "Ça lag"), D("actions.texte", "Texte"), D("actions.video", "Vidéo") };
                case Blocks.Volume: return new List<Def> { D("volume.general", "Volume général"), D("volume.presets", "Préréglages et « Couper tout sauf le jeu »"), D("volume.applis", "Volume de chaque appli") };
                case Blocks.Minuteur: return new List<Def> { D("minuteur.horloge", "Heure et date"), D("minuteur.rapides", "Boutons 5, 10, 15 et 30 min"), D("minuteur.nouveau", "Minuteur sur mesure (nom, durée, répéter)") };
                case Blocks.Musique: return new List<Def> { D("musique.titre", "Titre en cours"), D("musique.boutons", "Boutons précédent, lecture, suivant") };
                case Blocks.Serveurs: return new List<Def> { D("serveurs.eteints", "Serveurs éteints"), D("serveurs.joueurs", "Liste des joueurs connectés") };
                case Blocks.Streams: return new List<Def> { D("streams.aide", "Texte d'aide quand aucun live n'est ouvert") };
            }
            return new List<Def>();
        }
    }

    /// <summary>Préréglages de volume : ce qu'il faut régler, sans toucher au son (testé à part).</summary>
    public static class Presets
    {
        public class Target { public string Key; public double Volume = -1; public bool? Mute; }

        static string K(string key)
        {
            key = (key ?? "").Trim();
            if (key.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) key = key.Substring(0, key.Length - 4);
            return key.ToLowerInvariant();
        }

        /// <summary>Photographie de l'état actuel (général + chaque appli ouverte).</summary>
        public static VolPreset Capture(string name, double master, IEnumerable<KeyValuePair<string, double>> apps, IEnumerable<string> muted)
        {
            var p = new VolPreset { Name = (name ?? "").Trim(), Master = Clamp(master) };
            foreach (var a in apps ?? new KeyValuePair<string, double>[0]) p.Apps[K(a.Key)] = Clamp(a.Value);
            foreach (var m in muted ?? new string[0]) if (!p.Muted.Contains(K(m))) p.Muted.Add(K(m));
            return p;
        }

        /// <summary>Ce qu'un préréglage change pour les applis ouvertes en ce moment (les absentes sont ignorées).</summary>
        public static List<Target> Plan(VolPreset p, IEnumerable<string> open)
        {
            var res = new List<Target>();
            if (p == null) return res;
            foreach (var key in open ?? new string[0])
            {
                var t = new Target { Key = key };
                double v;
                if (p.Apps != null && p.Apps.TryGetValue(K(key), out v)) { t.Volume = Clamp(v); t.Mute = p.Muted != null && p.Muted.Contains(K(key)); }
                else if (p.Others >= 0) { t.Volume = Clamp(p.Others); t.Mute = false; }
                else continue;
                res.Add(t);
            }
            return res;
        }

        /// <summary>« Couper tout sauf le jeu » : les applis à couper (celles qui ne le sont pas déjà, hors jeu). Vide si le jeu ne fait pas de son.</summary>
        public static List<string> AllButGame(IEnumerable<KeyValuePair<string, bool>> openAndMuted, string gameExe)
        {
            var list = (openAndMuted ?? new KeyValuePair<string, bool>[0]).ToList();
            string game = K(gameExe);
            if (game.Length == 0 || !list.Any(a => K(a.Key) == game)) return new List<string>();
            return list.Where(a => K(a.Key) != game && !a.Value).Select(a => a.Key).ToList();
        }

        public static bool Same(string a, string b) { return K(a) == K(b); }
        static double Clamp(double v) { return double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(1, v)); }

        /// <summary>Nom libre pour un nouveau préréglage.</summary>
        public static string FreeName(IEnumerable<VolPreset> existing)
        {
            var names = new HashSet<string>((existing ?? new VolPreset[0]).Select(p => p.Name ?? ""), StringComparer.OrdinalIgnoreCase);
            for (int i = 1; ; i++) if (!names.Contains("Préréglage " + i)) return "Préréglage " + i;
        }
    }

    /// <summary>Minuteur : lecture de la durée tapée et affichage du temps restant.</summary>
    public static class Countdown
    {
        public const int Max = 24 * 3600;

        /// <summary>« 5 » = 5 min ; « 5:30 » ; « 1:02:03 » ; « 1h », « 1h30 », « 90s », « 20min ». 0 si ce n'est pas une durée.</summary>
        public static int Parse(string s)
        {
            s = (s ?? "").Trim().ToLowerInvariant().Replace(" ", "");
            if (s.Length == 0) return 0;
            long total;
            var m = Regex.Match(s, @"\A(\d{1,3}):(\d{1,2})(?::(\d{1,2}))?\z");
            if (m.Success)
            {
                long a = long.Parse(m.Groups[1].Value), b = long.Parse(m.Groups[2].Value);
                if (m.Groups[3].Success) { long c = long.Parse(m.Groups[3].Value); if (b > 59 || c > 59) return 0; total = a * 3600 + b * 60 + c; }
                else { if (b > 59) return 0; total = a * 60 + b; }
            }
            else
            {
                m = Regex.Match(s, @"\A(?:(\d{1,3})h)?(?:(\d{1,4})(?:(?:min|mn|m)|(?!\d*s)))?(?:(\d{1,5})s)?\z");
                if (!m.Success || (!m.Groups[1].Success && !m.Groups[2].Success && !m.Groups[3].Success)) return 0;
                total = (m.Groups[1].Success ? long.Parse(m.Groups[1].Value) * 3600 : 0)
                      + (m.Groups[2].Success ? long.Parse(m.Groups[2].Value) * 60 : 0)
                      + (m.Groups[3].Success ? long.Parse(m.Groups[3].Value) : 0);
            }
            return total <= 0 || total > Max ? 0 : (int)total;
        }

        /// <summary>« 4:59 », « 1:02:03 ».</summary>
        public static string Format(int seconds)
        {
            if (seconds < 0) seconds = 0;
            int h = seconds / 3600, m = seconds % 3600 / 60, s = seconds % 60;
            return h > 0 ? h + ":" + m.ToString("00") + ":" + s.ToString("00") : m + ":" + s.ToString("00");
        }

        /// <summary>Durée d'une partie : « 12 min », « 1 h 05 ».</summary>
        public static string Span(TimeSpan t)
        {
            if (t.TotalMinutes < 1) return "moins d'une minute";
            int h = (int)t.TotalHours, m = t.Minutes;
            return h > 0 ? h + " h " + m.ToString("00") : m + " min";
        }
    }

    /// <summary>Un minuteur : nom, durée, répétition, heure de fin (texte, pour survivre à un redémarrage).</summary>
    public class RTimer
    {
        public string Name = "";
        public int Seconds;
        public bool Repeat;
        public string End = "";       // heure de fin, « yyyy-MM-dd HH:mm:ss » ; vide = à l'arrêt
        public bool Ringing;          // terminé, pas encore vu
        [ScriptIgnore] public DateTime LastRing;   // dernière sonnerie (rappel tant que ce n'est pas « vu »)
        [ScriptIgnore] public int Rings;

        const string F = "yyyy-MM-dd HH:mm:ss";
        [ScriptIgnore]
        public DateTime? EndTime
        {
            get { DateTime d; return DateTime.TryParseExact(End ?? "", F, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : (DateTime?)null; }
            set { End = value == null ? "" : value.Value.ToString(F, CultureInfo.InvariantCulture); }
        }
    }

    /// <summary>Plusieurs minuteurs en même temps : lancement, fin, répétition. Testé sans horloge réelle.</summary>
    public static class Timers
    {
        public const int MaxCount = 6;

        /// <summary>Lance un minuteur. Null si la durée n'est pas valable ou s'il y en a déjà trop.</summary>
        public static RTimer Start(List<RTimer> list, string name, int seconds, bool repeat, DateTime now)
        {
            if (seconds <= 0 || seconds > Countdown.Max || list.Count >= MaxCount) return null;
            name = (name ?? "").Trim();
            if (name.Length > 24) name = name.Substring(0, 24);
            var t = new RTimer { Name = name, Seconds = seconds, Repeat = repeat };
            t.EndTime = now.AddSeconds(seconds);
            list.Add(t);
            return t;
        }

        /// <summary>Secondes restantes (0 si terminé ou à l'arrêt).</summary>
        public static int Left(RTimer t, DateTime now)
        {
            var e = t.EndTime;
            return e == null ? 0 : Math.Max(0, (int)Math.Ceiling((e.Value - now).TotalSeconds));
        }

        /// <summary>Fait avancer les minuteurs : rend ceux qui viennent de finir. Un minuteur répété repart tout seul
        /// (une seule sonnerie même si plusieurs tours ont été manqués, PC éteint par exemple).</summary>
        public static List<RTimer> Tick(List<RTimer> list, DateTime now)
        {
            var done = new List<RTimer>();
            foreach (var t in list)
            {
                var e = t.EndTime;
                if (e == null || e.Value > now) continue;
                done.Add(t);
                t.Ringing = true;
                t.LastRing = now; t.Rings = 1;
                if (t.Repeat && t.Seconds > 0)
                {
                    long missed = (long)((now - e.Value).TotalSeconds / t.Seconds) + 1;
                    t.EndTime = e.Value.AddSeconds(missed * t.Seconds);
                }
                else t.EndTime = null;
            }
            return done;
        }

        /// <summary>« Vu » : la sonnerie s'arrête ; un minuteur non répété disparaît.</summary>
        public static void Seen(List<RTimer> list, RTimer t)
        {
            t.Ringing = false; t.Rings = 0;
            if (t.EndTime == null) list.Remove(t);
        }

        public static string Label(RTimer t) { return string.IsNullOrEmpty(t.Name) ? "Minuteur" : t.Name; }

        public const int InsistEvery = 30, InsistMax = 10;

        /// <summary>Rappel : les minuteurs qui sonnent encore et qu'il faut refaire sonner (toutes les 30 s, dix fois au plus).</summary>
        public static List<RTimer> Insist(List<RTimer> list, DateTime now, bool on)
        {
            var res = new List<RTimer>();
            if (!on) return res;
            foreach (var t in list)
            {
                if (!t.Ringing || t.Rings <= 0 || t.Rings >= InsistMax || (now - t.LastRing).TotalSeconds < InsistEvery) continue;
                t.LastRing = now; t.Rings++;
                res.Add(t);
            }
            return res;
        }

        /// <summary>Relus après un redémarrage : les minuteurs abîmés sont retirés.</summary>
        public static List<RTimer> Clean(List<RTimer> saved)
        {
            return (saved ?? new List<RTimer>()).Where(t => t != null && t.Seconds > 0 && t.Seconds <= Countdown.Max && (t.EndTime != null || t.Ringing)).Take(MaxCount).ToList();
        }
    }

    /// <summary>Largeur des colonnes tirées à la souris.</summary>
    public static class Sizes
    {
        public const double Min = 200, Max = 640;
        /// <summary>Largeur enregistrée si elle est valable, sinon celle d'origine.</summary>
        public static double Width(double saved, double def)
        {
            if (double.IsNaN(saved) || saved <= 0) return def;
            return Math.Max(Min, Math.Min(Max, Math.Round(saved)));
        }
    }

    /// <summary>Musique : le titre en cours, lu dans le titre de la fenêtre de Spotify.</summary>
    public static class Music
    {
        /// <summary>« Artiste - Titre » quand Spotify joue ; null quand il est en pause (sa fenêtre s'appelle alors « Spotify… ») ou fermé.</summary>
        public static string Title(string windowTitle)
        {
            var s = (windowTitle ?? "").Trim();
            if (s.Length == 0 || s.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase)) return null;
            return s.Length > 90 ? s.Substring(0, 90) + "…" : s;
        }

        static readonly string[] Browsers = { "chrome", "msedge", "firefox", "opera", "brave", "vivaldi" };
        static readonly string[] Sites = { "YouTube Music", "YouTube", "SoundCloud", "Deezer" };

        /// <summary>Titre lu dans le titre d'une fenêtre : Spotify, VLC, ou l'onglet affiché d'un navigateur sur un site de musique. Null sinon.</summary>
        public static string FromWindow(string process, string windowTitle)
        {
            var p = (process ?? "").ToLowerInvariant();
            var s = (windowTitle ?? "").Trim();
            if (s.Length == 0) return null;
            if (p == "spotify") return Title(s);
            if (p == "vlc")
            {
                int i = s.LastIndexOf(" - ", StringComparison.Ordinal);
                return i > 0 && s.IndexOf("VLC", i, StringComparison.OrdinalIgnoreCase) >= 0 ? Title(s.Substring(0, i)) : null;
            }
            if (!Browsers.Contains(p)) return null;
            foreach (var site in Sites)
            {
                int i = s.IndexOf(" - " + site, StringComparison.OrdinalIgnoreCase);
                if (i <= 0) continue;
                var t = Regex.Replace(s.Substring(0, i), @"^\(\d+\+?\)\s*", "").Trim();   // « (3) Titre » : le compteur de notifications
                return t.Length == 0 ? null : Title(t) + "  ·  " + site;
            }
            return null;
        }
    }

    /// <summary>Volume réglé pour chaque personne du vocal, retenu d'une fois sur l'autre.</summary>
    public static class Voices
    {
        static int Clamp(int v) { return Math.Max(0, Math.Min(200, v)); }

        /// <summary>Le volume à remettre à quelqu'un qui arrive ; null si rien n'est retenu ou s'il l'a déjà.</summary>
        public static int? ToApply(Dictionary<string, int> saved, string id, int current)
        {
            int v;
            if (saved == null || id == null || !saved.TryGetValue(id, out v)) return null;
            v = Clamp(v);
            return v == current ? (int?)null : v;
        }

        /// <summary>100 % est le réglage d'origine : inutile de le retenir.</summary>
        public static void Remember(Dictionary<string, int> saved, string id, int volume)
        {
            if (saved == null || string.IsNullOrEmpty(id)) return;
            if (Clamp(volume) == 100) { saved.Remove(id); return; }
            if (!saved.ContainsKey(id) && saved.Count >= 300) saved.Remove(saved.Keys.First());
            saved[id] = Clamp(volume);
        }
    }

    /// <summary>Derniers messages reçus de Discord, gardés tant que MyDashboard est ouvert.</summary>
    public class KeptMessage { public string Title = "", Body = "", IconUrl; public DateTime When; }

    public static class Recent
    {
        public const int Max = 10;
        /// <summary>Ajoute en tête ; au-delà de dix, les plus anciens partent. Un message identique au précédent n'est pas répété.</summary>
        public static bool Add(List<KeptMessage> list, KeptMessage m)
        {
            if (m == null || (string.IsNullOrWhiteSpace(m.Title) && string.IsNullOrWhiteSpace(m.Body))) return false;
            if (list.Count > 0 && list[0].Title == m.Title && list[0].Body == m.Body && (m.When - list[0].When).TotalSeconds < 5) return false;
            list.Insert(0, m);
            while (list.Count > Max) list.RemoveAt(list.Count - 1);
            return true;
        }

        public static string Ago(DateTime when, DateTime now)
        {
            var d = now - when;
            if (d.TotalSeconds < 60) return "à l'instant";
            if (d.TotalMinutes < 60) return "il y a " + (int)d.TotalMinutes + " min";
            return when.ToString("HH:mm");
        }
    }

    /// <summary>Petite courbe du ping (deux dernières minutes).</summary>
    public static class Spark
    {
        /// <summary>Points de la courbe dans un cadre w × h. Une mesure perdue (valeur négative) monte tout en haut.
        /// L'échelle va au moins jusqu'à 100 ms, pour qu'un ping stable ne paraisse pas en dents de scie.</summary>
        public static List<KeyValuePair<double, double>> Points(IList<double> ms, double w, double h)
        {
            var res = new List<KeyValuePair<double, double>>();
            if (ms == null || ms.Count < 2 || w <= 0 || h <= 0) return res;
            double top = Math.Max(100, ms.Max());
            for (int i = 0; i < ms.Count; i++)
            {
                double v = ms[i] < 0 ? top : Math.Min(top, ms[i]);
                res.Add(new KeyValuePair<double, double>(w * i / (ms.Count - 1), h - h * v / top));
            }
            return res;
        }

        /// <summary>Le pire ping de la série (pertes à part), pour la légende.</summary>
        public static double Worst(IList<double> ms) { return ms == null || !ms.Any(v => v >= 0) ? 0 : ms.Where(v => v >= 0).Max(); }
        public static int Lost(IList<double> ms) { return ms == null ? 0 : ms.Count(v => v < 0); }
    }

    /// <summary>Rythme des échanges avec Discord : ne rien demander quand ça ne sert à rien.</summary>
    public static class Pace
    {
        /// <summary>Faut-il parcourir l'interface de Discord (coûteux pour lui) ? Seulement connecté et dans un salon vocal.</summary>
        public static bool ShouldScan(bool discordOpen, bool known, bool inVoice) { return discordOpen && known && inVoice; }

        /// <summary>Attente avant le prochain passage, en millisecondes.</summary>
        public static int WatchDelay(bool discordOpen, bool known, bool inVoice, bool autoWatch)
        {
            if (!discordOpen) return 15000;
            if (!known || !inVoice) return 8000;
            return autoWatch ? 2000 : 6000;
        }

        /// <summary>Attente avant de retenter la connexion : 5 s si Discord est ouvert, de plus en plus long (30 s au plus) s'il est fermé.</summary>
        public static int RetryDelay(int failures, bool discordOpen)
        {
            if (discordOpen) return 5000;
            return Math.Min(30000, 5000 * Math.Max(1, failures));
        }
    }

    /// <summary>Droits demandés à Discord. Couper le micro ou régler le volume de quelqu'un demande « rpc.voice.write ».</summary>
    public static class Scopes
    {
        public const string Write = "rpc.voice.write";
        /// <summary>Essais dans l'ordre : tout, puis sans les notifications, puis comme avant (sans le contrôle), puis le vocal seul.</summary>
        public static readonly string[][] Attempts =
        {
            new[] { "rpc", "identify", "rpc.voice.read", Write, "rpc.notifications.read" },
            new[] { "rpc", "identify", "rpc.voice.read", Write },
            new[] { "rpc", "identify", "rpc.voice.read", "rpc.notifications.read" },
            new[] { "rpc", "identify", "rpc.voice.read" },
        };

        public static bool CanWrite(string granted)
        {
            return (granted ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries).Contains(Write);
        }
    }

    /// <summary>Petites mises en forme du bloc « Partie en cours ».</summary>
    public static class GameText
    {
        public static string Ms(double ms, double lost) { return lost > 0 ? "Coupé" : Math.Round(ms).ToString(CultureInfo.InvariantCulture) + " ms"; }
        public static string Deg(double c) { return c <= 0 ? "—" : Math.Round(c).ToString(CultureInfo.InvariantCulture) + " °C"; }
        public static string Pct(double p) { return Math.Round(Math.Max(0, Math.Min(100, p))).ToString(CultureInfo.InvariantCulture) + " %"; }
        public static string Go(double mo) { return (mo / 1024).ToString("0.0", CultureInfo.GetCultureInfo("fr-FR")) + " Go"; }
        /// <summary>0 = normal, 1 = à surveiller, 2 = mauvais.</summary>
        public static int PingLevel(double ms, double lost) { return lost > 0 || ms >= 150 ? 2 : ms >= 80 ? 1 : 0; }
        public static int TempLevel(double c, bool cpu) { return c <= 0 ? 0 : c >= (cpu ? 95 : 88) ? 2 : c >= (cpu ? 85 : 80) ? 1 : 0; }
    }
}
