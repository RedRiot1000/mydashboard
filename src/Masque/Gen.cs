using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace MyDashboard.MasqueApp
{
    // Générateur de fausses identités cohérentes (françaises)
    public static class Gen
    {
        static readonly RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider();

        public static int Next(int max)
        {
            if (max <= 1) return 0;
            var b = new byte[4];
            uint limit = uint.MaxValue - (uint.MaxValue % (uint)max);
            uint v;
            do { rng.GetBytes(b); v = BitConverter.ToUInt32(b, 0); } while (v >= limit);
            return (int)(v % (uint)max);
        }

        static T Pick<T>(T[] a) { return a[Next(a.Length)]; }

        static readonly string[] Men = { "Lucas", "Hugo", "Louis", "Gabriel", "Arthur", "Jules", "Adam", "Raphaël", "Léo", "Nathan",
            "Thomas", "Maxime", "Antoine", "Julien", "Romain", "Nicolas", "Alexandre", "Baptiste", "Mathis", "Théo",
            "Paul", "Victor", "Quentin", "Clément", "Valentin", "Kevin", "Florian", "Damien", "Sébastien", "Benoît" };
        static readonly string[] Women = { "Emma", "Jade", "Louise", "Alice", "Chloé", "Léa", "Manon", "Camille", "Inès", "Sarah",
            "Julie", "Laura", "Marie", "Pauline", "Clara", "Lucie", "Anaïs", "Mathilde", "Charlotte", "Juliette",
            "Océane", "Margaux", "Élodie", "Audrey", "Céline", "Amandine", "Justine", "Noémie", "Zoé", "Agathe" };
        static readonly string[] Last = { "Martin", "Bernard", "Dubois", "Thomas", "Robert", "Richard", "Petit", "Durand", "Leroy", "Moreau",
            "Simon", "Laurent", "Lefebvre", "Michel", "Garcia", "David", "Bertrand", "Roux", "Vincent", "Fournier",
            "Morel", "Girard", "André", "Lefèvre", "Mercier", "Dupont", "Lambert", "Bonnet", "François", "Martinez",
            "Legrand", "Garnier", "Faure", "Rousseau", "Blanc", "Guérin", "Muller", "Henry", "Roussel", "Nicolas",
            "Perrin", "Morin", "Mathieu", "Clément", "Gauthier", "Dumont", "Lopez", "Fontaine", "Chevalier", "Robin" };
        static readonly string[] Nouns = { "Loup", "Renard", "Pixel", "Nuage", "Comete", "Tigre", "Hibou", "Corbeau", "Panda", "Faucon",
            "Lynx", "Orage", "Galet", "Cactus", "Biscuit", "Ninja", "Pirate", "Robot", "Dragon", "Castor",
            "Requin", "Flocon", "Volcan", "Meteore", "Koala", "Phoenix", "Golem", "Yeti", "Kraken", "Ours" };
        static readonly string[] Adjs = { "Gris", "Rouge", "Bleu", "Fou", "Calme", "Rapide", "Sombre", "Doux", "Sauvage", "Brave",
            "Discret", "Noir", "Lunaire", "Polaire", "Electrique", "Timide", "Agile", "Furtif", "Zen", "Givre" };
        static readonly string[] Streets = { "rue des Lilas", "avenue Jean Jaurès", "rue Victor Hugo", "boulevard Voltaire", "rue de la République",
            "rue Pasteur", "allée des Tilleuls", "rue du Moulin", "chemin des Vignes", "rue des Écoles", "place de la Mairie",
            "rue Gambetta", "impasse des Roses", "rue de la Gare", "avenue de la Libération", "rue des Peupliers" };
        static readonly string[][] Cities = {
            new[] { "69003", "Lyon" }, new[] { "44000", "Nantes" }, new[] { "35000", "Rennes" }, new[] { "59000", "Lille" },
            new[] { "33000", "Bordeaux" }, new[] { "31000", "Toulouse" }, new[] { "34000", "Montpellier" }, new[] { "67000", "Strasbourg" },
            new[] { "38000", "Grenoble" }, new[] { "21000", "Dijon" }, new[] { "37000", "Tours" }, new[] { "49000", "Angers" },
            new[] { "51100", "Reims" }, new[] { "57000", "Metz" }, new[] { "54000", "Nancy" }, new[] { "76000", "Rouen" },
            new[] { "14000", "Caen" }, new[] { "87000", "Limoges" }, new[] { "63000", "Clermont-Ferrand" }, new[] { "45000", "Orléans" },
            new[] { "29200", "Brest" }, new[] { "72000", "Le Mans" }, new[] { "80000", "Amiens" }, new[] { "86000", "Poitiers" },
            new[] { "25000", "Besançon" }, new[] { "30000", "Nîmes" }, new[] { "66000", "Perpignan" }, new[] { "64000", "Pau" },
            new[] { "74000", "Annecy" }, new[] { "84000", "Avignon" } };

        public static Identity NewIdentity(int pwLen, bool symbols)
        {
            var id = new Identity();
            id.Id = Guid.NewGuid().ToString("N");
            id.Created = DateTime.Now.ToString("o", CultureInfo.InvariantCulture);
            RerollNames(id);
            id.Pseudo = Pseudo(id);
            id.Naissance = Birth();
            RerollAddress(id);
            id.Mdp = Password(pwLen, symbols);
            id.EmailMode = "tm";
            return id;
        }

        public static void RerollNames(Identity id)
        {
            id.Genre = Next(2) == 0 ? "H" : "F";
            id.Prenom = Pick(id.Genre == "H" ? Men : Women);
            id.Nom = Pick(Last);
        }
        public static void RerollFirst(Identity id) { id.Prenom = Pick(id.Genre == "F" ? Women : Men); }
        public static void RerollLast(Identity id) { id.Nom = Pick(Last); }

        public static void RerollAddress(Identity id)
        {
            id.Adresse = (1 + Next(120)) + " " + Pick(Streets);
            var c = Pick(Cities);
            id.CodePostal = c[0]; id.Ville = c[1];
        }

        public static string Pseudo(Identity id)
        {
            switch (Next(4))
            {
                case 0: return Pick(Nouns) + Pick(Adjs) + (10 + Next(90));
                case 1: return Pick(Nouns) + Pick(Adjs);
                case 2: { var n = Plain(id.Nom); var p = Plain(id.Prenom); if (p.Length == 0) goto default; return p + (n.Length > 0 ? n.Substring(0, 1) : "") + (100 + Next(900)); }
                default: return "x" + Pick(Nouns) + Pick(Adjs) + "x";
            }
        }

        public static string Birth()
        {
            var today = DateTime.Today;
            var d = today.AddYears(-48).AddDays(Next(27 * 365));   // entre 21 et 48 ans
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        }

        const string Up = "ABCDEFGHJKLMNPQRSTUVWXYZ", Low = "abcdefghijkmnopqrstuvwxyz", Dig = "23456789", Sym = "!@#$%&*-_+?";

        public static string Password(int len, bool symbols)
        {
            if (len < 8) len = 8;
            var all = Up + Low + Dig + (symbols ? Sym : "");
            var c = new char[len];
            c[0] = Up[Next(Up.Length)]; c[1] = Low[Next(Low.Length)]; c[2] = Dig[Next(Dig.Length)];
            int start = 3;
            if (symbols) { c[3] = Sym[Next(Sym.Length)]; start = 4; }
            for (int i = start; i < len; i++) c[i] = all[Next(all.Length)];
            for (int i = len - 1; i > 0; i--) { int j = Next(i + 1); var t = c[i]; c[i] = c[j]; c[j] = t; }
            return new string(c);
        }

        // Retire accents et caractères spéciaux (pour adresses e-mail)
        public static string Plain(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var n = s.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var ch in n)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
                if (char.IsLetterOrDigit(ch) && ch < 128) sb.Append(ch);
            }
            return sb.ToString();
        }

        public static string MailLocal(Identity id)
        {
            var p = Plain(id.Pseudo).ToLowerInvariant();
            if (p.Length < 3) p = Plain(id.Prenom).ToLowerInvariant() + Plain(id.Nom).ToLowerInvariant();
            if (p.Length > 20) p = p.Substring(0, 20);
            return p + (100 + Next(900));
        }

        public static string SiteSlug(string site)
        {
            var s = (site ?? "").Trim().ToLowerInvariant();
            foreach (var pre in new[] { "https://", "http://", "www." }) if (s.StartsWith(pre)) s = s.Substring(pre.Length);
            int slash = s.IndexOf('/'); if (slash >= 0) s = s.Substring(0, slash);
            int dot = s.LastIndexOf('.'); if (dot > 0) s = s.Substring(0, dot);
            s = Plain(s).ToLowerInvariant();
            if (s.Length > 24) s = s.Substring(0, 24);
            return s;
        }
    }
}
