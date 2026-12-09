using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace MyDashboard.CoffreApp
{
    public class VaultError : Exception { public VaultError(string m) : base(m) { } }
    public class WrongPassword : VaultError { public WrongPassword(string m) : base(m) { } }

    /// <summary>Un compte. Les champs sont gardés tels quels dans un dictionnaire : ce que CoffreFort ou l'appli Android ajoutent n'est jamais perdu.</summary>
    public class Entry
    {
        public readonly Dictionary<string, object> D;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public Entry(Dictionary<string, object> d) { D = d; }

        string S(string k) { object v; return D.TryGetValue(k, out v) && v != null ? Convert.ToString(v, Inv) : ""; }
        double N(string k) { object v; double x; return D.TryGetValue(k, out v) && v != null && double.TryParse(Convert.ToString(v, Inv), NumberStyles.Float, Inv, out x) ? x : 0; }

        public string Id { get { return S("id"); } }
        public string Site { get { return S("site"); } set { D["site"] = value ?? ""; } }
        public string Username { get { return S("username"); } set { D["username"] = value ?? ""; } }
        public string Email { get { return S("email"); } set { D["email"] = value ?? ""; } }
        public string Password { get { return S("password"); } set { D["password"] = value ?? ""; } }
        public string Url { get { return S("url"); } set { D["url"] = value ?? ""; } }
        public string Notes { get { return S("notes"); } set { D["notes"] = value ?? ""; } }
        public string Category { get { return S("category"); } set { D["category"] = value ?? ""; } }
        /// <summary>Clé de double authentification (facultative) : clé secrète ou lien otpauth://.</summary>
        public string Totp { get { return S("totp"); } set { if (string.IsNullOrEmpty(value)) D.Remove("totp"); else D["totp"] = value; } }
        public bool Favorite { get { object v; return D.TryGetValue("favorite", out v) && v is bool && (bool)v; } set { D["favorite"] = value; } }
        public double Created { get { return N("created"); } }
        public double Modified { get { return N("modified"); } }
        public double PwChanged { get { return N("pw_changed"); } }
        public List<string> Apps
        {
            get { object v; var l = new List<string>(); if (D.TryGetValue("apps", out v) && v is IEnumerable && !(v is string)) foreach (var x in (IEnumerable)v) if (x != null) l.Add(x.ToString()); return l; }
            set { D["apps"] = (value ?? new List<string>()).ToArray(); }
        }
        /// <summary>Identifiant affiché : le pseudo, sinon l'e-mail.</summary>
        public string Login { get { return Username.Length > 0 ? Username : Email; } }
    }

    /// <summary>
    /// Le coffre de CoffreFort, au même format (v2) : une clé de données aléatoire chiffre le contenu (AES-256-GCM),
    /// et elle est enfermée dans deux serrures Argon2id, le mot de passe maître et la clé de secours.
    /// Si une autre appli (l'ancien CoffreFort) écrit le fichier en même temps, les changements sont fusionnés compte par compte.
    /// </summary>
    public class VaultFile
    {
        public const string Format = "coffrefort";
        public const int Version = 2;
        public const string RecoveryAlphabet = "ABCDEFGHJKMNPQRSTVWXYZ23456789";
        public static readonly string[] DefaultCategories = { "Jeux", "Réseaux sociaux", "Mails", "Banque", "Achats", "Travail" };
        /// <summary>~256 Mio et 10 passes : comme CoffreFort. Les tests mettent des réglages légers.</summary>
        public static int KdfTime = 10, KdfMemory = 256 * 1024, KdfLanes = 4;

        static string dataDir;
        public static string DataDir
        {
            get { return dataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoffreFort"); }
            set { dataDir = value; }
        }
        public static string DefaultPath { get { return Path.Combine(DataDir, "coffre.vault"); } }

        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static readonly RandomNumberGenerator Rng = RandomNumberGenerator.Create();

        public readonly string FilePath;
        public List<Entry> Entries = new List<Entry>();
        public List<string> Categories = new List<string>();
        public List<object> Paired = new List<object>();
        byte[] key;
        Dictionary<string, object> slots = new Dictionary<string, object>();
        bool slotsChanged;
        byte[] suspended;
        // dernier état connu du disque (pour fusionner les changements faits ailleurs)
        string diskHash;
        Dictionary<string, double> baseMod = new Dictionary<string, double>();
        string baseCats, basePaired;
        public event Action Saved;
        public DateTime MasterAt;      // dernière ouverture par mot de passe maître (ou clé de secours)

        public VaultFile(string path) { FilePath = path; }

        public bool Exists { get { return File.Exists(FilePath); } }
        public bool Unlocked { get { return key != null; } }
        public bool Suspended { get { return suspended != null; } }
        public bool HasRecovery { get { return slots.ContainsKey("recovery"); } }

        // ================================================================== outils

        public static byte[] Random(int n) { var b = new byte[n]; Rng.GetBytes(b); return b; }
        public static double Now() { return (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }
        static string B64(byte[] b) { return Convert.ToBase64String(b); }
        static byte[] B64d(object s) { return Convert.FromBase64String(Convert.ToString(s, CultureInfo.InvariantCulture)); }
        static int I(Dictionary<string, object> d, string k) { return Convert.ToInt32(d[k], CultureInfo.InvariantCulture); }

        static byte[] Derive(string secret, Dictionary<string, object> kdf)
        {
            var name = kdf.ContainsKey("name") ? Convert.ToString(kdf["name"]) : "argon2id";
            if (name != "argon2id") throw new VaultError("Méthode de dérivation inconnue : " + name);
            var pw = Encoding.UTF8.GetBytes(secret);
            try { return Argon2id.Hash(pw, B64d(kdf["salt"]), I(kdf, "time_cost"), I(kdf, "memory_cost"), I(kdf, "parallelism"), 32); }
            finally { Array.Clear(pw, 0, pw.Length); }
        }

        static Dictionary<string, object> Wrap(byte[] dataKey, string secret, string name)
        {
            var kdf = new Dictionary<string, object> { { "time_cost", KdfTime }, { "memory_cost", KdfMemory }, { "parallelism", KdfLanes }, { "name", "argon2id" }, { "salt", B64(Random(16)) } };
            var nonce = Random(12);
            var k = Derive(secret, kdf);
            try
            {
                var w = AesGcm.Encrypt(k, nonce, dataKey, Canon.Bytes(new Dictionary<string, object> { { "slot", name }, { "kdf", kdf } }));
                return new Dictionary<string, object> { { "kdf", kdf }, { "nonce", B64(nonce) }, { "wrapped", B64(w) } };
            }
            finally { Array.Clear(k, 0, k.Length); }
        }

        static byte[] Unwrap(Dictionary<string, object> slot, string secret, string name)
        {
            var kdf = (Dictionary<string, object>)slot["kdf"];
            var k = Derive(secret, kdf);
            try { return AesGcm.Decrypt(k, B64d(slot["nonce"]), B64d(slot["wrapped"]), Canon.Bytes(new Dictionary<string, object> { { "slot", name }, { "kdf", kdf } })); }
            catch (CryptographicException) { throw new WrongPassword(name == "recovery" ? "Clé de secours incorrecte." : "Mot de passe incorrect."); }
            finally { Array.Clear(k, 0, k.Length); }
        }

        static byte[] ContentAad() { return Canon.Bytes(new Dictionary<string, object> { { "format", Format }, { "version", Version } }); }

        public static string NewRecoveryKey()
        {
            var b = Random(30);
            var sb = new StringBuilder();
            for (int i = 0; i < 30; i++)
            {
                if (i > 0 && i % 5 == 0) sb.Append('-');
                // 256 n'est pas un multiple de 30 : on retire les octets qui fausseraient le tirage
                int x = b[i];
                while (x >= 240) { x = Random(1)[0]; }
                sb.Append(RecoveryAlphabet[x % 30]);
            }
            return sb.ToString();
        }

        /// <summary>Tolère minuscules, espaces et tirets oubliés ou en trop.</summary>
        public static string NormalizeRecovery(string text)
        {
            var raw = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            var sb = new StringBuilder();
            for (int i = 0; i < raw.Length; i++) { if (i > 0 && i % 5 == 0) sb.Append('-'); sb.Append(raw[i]); }
            return sb.ToString();
        }

        // ================================================================== ouverture

        Dictionary<string, object> ReadBlob(out string hash)
        {
            var bytes = File.ReadAllBytes(FilePath);
            hash = Hash(bytes);
            Dictionary<string, object> blob;
            try { blob = Json.DeserializeObject(Encoding.UTF8.GetString(bytes)) as Dictionary<string, object>; }
            catch { throw new VaultError("Fichier de coffre illisible."); }
            if (blob == null || Convert.ToString(blob.ContainsKey("format") ? blob["format"] : null) != Format || !blob.ContainsKey("version") || Convert.ToInt32(blob["version"]) != Version)
                throw new VaultError("Fichier de coffre non reconnu.");
            return blob;
        }

        static string Hash(byte[] b) { using (var s = SHA256.Create()) return Convert.ToBase64String(s.ComputeHash(b)); }

        /// <summary>Contenu déchiffré d'un fichier : entrées, catégories, extensions associées.</summary>
        static Dictionary<string, object> Decrypt(Dictionary<string, object> blob, byte[] dataKey)
        {
            byte[] plain;
            try { plain = AesGcm.Decrypt(dataKey, B64d(blob["nonce"]), B64d(blob["ciphertext"]), ContentAad()); }
            catch (CryptographicException) { throw new VaultError("Le contenu du coffre est altéré ou corrompu."); }
            try { return (Dictionary<string, object>)Json.DeserializeObject(Encoding.UTF8.GetString(plain)); }
            finally { Array.Clear(plain, 0, plain.Length); }
        }

        static List<Entry> EntriesOf(Dictionary<string, object> data)
        {
            var l = new List<Entry>();
            object v;
            if (data.TryGetValue("entries", out v) && v is IEnumerable)
                foreach (var x in (IEnumerable)v) { var d = x as Dictionary<string, object>; if (d != null) l.Add(new Entry(d)); }
            return l;
        }
        static List<string> CatsOf(Dictionary<string, object> data)
        {
            object v;
            if (data.TryGetValue("categories", out v) && v is IEnumerable) return ((IEnumerable)v).Cast<object>().Select(x => Convert.ToString(x)).ToList();
            return DefaultCategories.ToList();
        }
        static List<object> PairedOf(Dictionary<string, object> data)
        {
            object v;
            if (data.TryGetValue("paired", out v) && v is IEnumerable) return ((IEnumerable)v).Cast<object>().ToList();
            return new List<object>();
        }

        void Open(Dictionary<string, object> blob, byte[] dataKey, string hash)
        {
            var data = Decrypt(blob, dataKey);
            Entries = EntriesOf(data); Categories = CatsOf(data); Paired = PairedOf(data);
            slots = (Dictionary<string, object>)blob["slots"]; slotsChanged = false;
            key = (byte[])dataKey.Clone();
            Remember(hash);
        }

        void Remember(string hash)
        {
            diskHash = hash;
            baseMod = Entries.Where(e => e.Id.Length > 0).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First().Modified);
            baseCats = Json.Serialize(Categories); basePaired = Json.Serialize(Paired);
        }

        public void Unlock(string password)
        {
            string h; var blob = ReadBlob(out h);
            var slotsD = (Dictionary<string, object>)blob["slots"];
            var k = Unwrap((Dictionary<string, object>)slotsD["master"], password, "master");
            try { Open(blob, k, h); } finally { Array.Clear(k, 0, k.Length); }
            forgetSuspended(); MasterAt = DateTime.Now;
        }

        public void UnlockRecovery(string recovery)
        {
            string h; var blob = ReadBlob(out h);
            var slotsD = (Dictionary<string, object>)blob["slots"];
            if (!slotsD.ContainsKey("recovery")) throw new VaultError("Ce coffre n'a pas de clé de secours.");
            var k = Unwrap((Dictionary<string, object>)slotsD["recovery"], NormalizeRecovery(recovery), "recovery");
            try { Open(blob, k, h); } finally { Array.Clear(k, 0, k.Length); }
            forgetSuspended(); MasterAt = DateTime.Now;
        }

        /// <summary>Crée le coffre et renvoie la clé de secours (à montrer une seule fois).</summary>
        public string Create(string password)
        {
            if (Exists) throw new VaultError("Un coffre existe déjà à cet emplacement.");
            var dk = Random(32);
            var rec = NewRecoveryKey();
            slots = new Dictionary<string, object> { { "master", Wrap(dk, password, "master") }, { "recovery", Wrap(dk, rec, "recovery") } };
            slotsChanged = true;
            key = dk;
            Entries = new List<Entry>(); Categories = DefaultCategories.ToList(); Paired = new List<object>();
            diskHash = null; baseMod = new Dictionary<string, double>();
            Save();
            MasterAt = DateTime.Now;
            return rec;
        }

        public void Lock()
        {
            if (key != null) Array.Clear(key, 0, key.Length);
            key = null;
            Entries = new List<Entry>(); Categories = new List<string>(); Paired = new List<object>();
            slots = new Dictionary<string, object>();
            forgetSuspended();
        }

        /// <summary>Verrouille, mais garde la clé chiffrée par Windows pour CE programme seulement : Windows Hello suffit pour rouvrir.</summary>
        public void Suspend()
        {
            if (key == null) return;
            var kept = (byte[])key.Clone();
            ProtectedMemory.Protect(kept, MemoryProtectionScope.SameProcess);
            var at = MasterAt;
            Lock();
            suspended = kept; MasterAt = at;
        }

        public void Resume()
        {
            if (suspended == null) throw new VaultError("Rien à rouvrir : le mot de passe maître est demandé.");
            var k = (byte[])suspended.Clone();
            ProtectedMemory.Unprotect(k, MemoryProtectionScope.SameProcess);
            try { string h; Open(ReadBlob(out h), k, h); }
            finally { Array.Clear(k, 0, k.Length); }
            forgetSuspended();
        }

        void forgetSuspended() { if (suspended != null) Array.Clear(suspended, 0, suspended.Length); suspended = null; }

        // ================================================================== écriture et fusion

        /// <summary>Reprend ce qu'une autre appli a écrit dans le fichier depuis la dernière lecture. Vrai si quelque chose a changé.</summary>
        public bool Sync()
        {
            if (key == null || !Exists) return false;
            string h; var blob = ReadBlob(out h);
            if (h == diskHash) return false;
            Dictionary<string, object> data;
            try { data = Decrypt(blob, key); }
            catch (VaultError) { throw new VaultError("Le fichier du coffre a été remplacé par un autre coffre. Verrouille puis rouvre-le."); }
            var disk = EntriesOf(data).Where(e => e.Id.Length > 0).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
            var mine = Entries.Where(e => e.Id.Length > 0).GroupBy(e => e.Id).ToDictionary(g => g.Key, g => g.First());
            var merged = new List<Entry>();
            foreach (var id in mine.Keys.Concat(disk.Keys.Where(k => !mine.ContainsKey(k))))
            {
                Entry o, d; double b;
                mine.TryGetValue(id, out o); disk.TryGetValue(id, out d);
                bool inBase = baseMod.TryGetValue(id, out b);
                if (o != null && d != null) merged.Add(d.Modified > o.Modified ? d : o);
                else if (o != null) { if (!inBase || o.Modified > b) merged.Add(o); }        // supprimé ailleurs, sauf si on vient de le changer
                else if (d != null) { if (!inBase || d.Modified > b) merged.Add(d); }        // ajouté ailleurs (ou supprimé ici)
            }
            Entries = merged;
            var diskCats = CatsOf(data);
            if (Json.Serialize(Categories) == baseCats) Categories = diskCats;
            var diskPaired = PairedOf(data);
            if (Json.Serialize(Paired) == basePaired) Paired = diskPaired;
            if (!slotsChanged) slots = (Dictionary<string, object>)blob["slots"];
            Remember(h);
            return true;
        }

        public void Save()
        {
            if (key == null) throw new VaultError("Coffre verrouillé.");
            Sync();
            var plain = Encoding.UTF8.GetBytes(Json.Serialize(new Dictionary<string, object>
                { { "entries", Entries.Select(e => e.D).ToList() }, { "paired", Paired }, { "categories", Categories } }));
            var nonce = Random(12);
            byte[] ct;
            try { ct = AesGcm.Encrypt(key, nonce, plain, ContentAad()); }
            finally { Array.Clear(plain, 0, plain.Length); }
            var blob = new Dictionary<string, object> { { "format", Format }, { "version", Version }, { "slots", slots }, { "nonce", B64(nonce) }, { "ciphertext", B64(ct) } };
            var bytes = Encoding.UTF8.GetBytes(Json.Serialize(blob));
            var dir = Path.GetDirectoryName(Path.GetFullPath(FilePath));
            Directory.CreateDirectory(dir);
            var tmp = Path.Combine(dir, ".coffre-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write)) { fs.Write(bytes, 0, bytes.Length); fs.Flush(true); }
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, FilePath + ".bak");
                else File.Move(tmp, FilePath);
            }
            finally { try { if (File.Exists(tmp)) File.Delete(tmp); } catch { } }
            slotsChanged = false;
            Remember(Hash(bytes));
            var h = Saved; if (h != null) try { h(); } catch { }
        }

        // ================================================================== serrures

        public void SetPassword(string pw)
        {
            if (key == null) throw new VaultError("Coffre verrouillé.");
            slots["master"] = Wrap(key, pw, "master"); slotsChanged = true;
            Save();
            MasterAt = DateTime.Now;
        }

        public void ChangePassword(string old, string pw)
        {
            if (key == null) throw new VaultError("Coffre verrouillé.");
            var k = Unwrap((Dictionary<string, object>)slots["master"], old, "master");
            bool same = k.SequenceEqual(key);
            Array.Clear(k, 0, k.Length);
            if (!same) throw new WrongPassword("Ancien mot de passe incorrect.");
            SetPassword(pw);
        }

        /// <summary>Nouvelle clé de secours : l'ancienne ne marche plus.</summary>
        public string RenewRecovery()
        {
            if (key == null) throw new VaultError("Coffre verrouillé.");
            var rec = NewRecoveryKey();
            slots["recovery"] = Wrap(key, rec, "recovery"); slotsChanged = true;
            Save();
            return rec;
        }

        // ================================================================== comptes

        public Entry Add(string site, string username, string password, string url = "", string notes = "", string email = "", string category = "", bool favorite = false)
        {
            double now = Now();
            var e = new Entry(new Dictionary<string, object>
            {
                { "id", Guid.NewGuid().ToString("N") }, { "site", site ?? "" }, { "username", username ?? "" }, { "email", email ?? "" }, { "password", password ?? "" },
                { "url", url ?? "" }, { "notes", notes ?? "" }, { "apps", new object[0] }, { "category", category ?? "" }, { "favorite", favorite }, { "created", now }, { "modified", now }
            });
            Entries.Add(e);
            Save();
            return e;
        }

        public int AddMany(IEnumerable<Dictionary<string, string>> items, string category = "")
        {
            double now = Now();
            int n = 0;
            foreach (var it in items)
            {
                Func<string, string> g = k => it.ContainsKey(k) ? it[k] ?? "" : "";
                Entries.Add(new Entry(new Dictionary<string, object>
                {
                    { "id", Guid.NewGuid().ToString("N") }, { "site", g("site") }, { "username", g("username") }, { "email", g("email") }, { "password", g("password") },
                    { "url", g("url") }, { "notes", g("notes") }, { "apps", new object[0] }, { "category", category ?? "" }, { "favorite", false }, { "created", now }, { "modified", now }
                }));
                if (g("totp").Length > 0 && Otp.Parse(g("totp")) != null) Entries[Entries.Count - 1].Totp = g("totp");
                n++;
            }
            if (n > 0) Save();
            return n;
        }

        /// <summary>Modifie un compte puis enregistre (la date du mot de passe suit s'il change).</summary>
        public void Update(Entry e, Action<Entry> change)
        {
            Sync();   // l'objet affiché peut dater d'avant une fusion : on modifie celui du coffre
            e = Entries.FirstOrDefault(x => x.Id == e.Id) ?? e;
            if (!Entries.Contains(e)) Entries.Add(e);
            var before = e.Password;
            change(e);
            if (e.Password != before) e.D["pw_changed"] = Now();
            e.D["modified"] = Now();
            Save();
        }

        public void Delete(Entry e)
        {
            Entries.RemoveAll(x => x.Id == e.Id);
            Save();
        }

        public List<Entry> Search(string q)
        {
            q = (q ?? "").Trim().ToLowerInvariant();
            var l = Entries.OrderBy(e => e.Site, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (q.Length == 0) return l;
            return l.Where(e => e.Site.ToLowerInvariant().Contains(q) || e.Username.ToLowerInvariant().Contains(q) || e.Email.ToLowerInvariant().Contains(q)
                || e.Url.ToLowerInvariant().Contains(q) || e.Category.ToLowerInvariant().Contains(q)).ToList();
        }
    }

    /// <summary>Réglages partagés avec CoffreFort (%LOCALAPPDATA%\CoffreFort\settings.json) : les clés inconnues sont gardées.</summary>
    public static class CoffreSettings
    {
        static Dictionary<string, object> d;
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static string FilePath { get { return Path.Combine(VaultFile.DataDir, "settings.json"); } }

        static Dictionary<string, object> D
        {
            get
            {
                if (d == null)
                {
                    try { if (File.Exists(FilePath)) d = Json.DeserializeObject(File.ReadAllText(FilePath, Encoding.UTF8)) as Dictionary<string, object>; } catch { }
                    if (d == null) d = new Dictionary<string, object> { { "backup_dir", "" }, { "last_backup", 0 } };
                }
                return d;
            }
        }

        public static void Reload() { d = null; }

        public static object Raw(string k) { object v; return D.TryGetValue(k, out v) ? v : null; }
        public static string Str(string k, string def = "") { var v = Raw(k); return v == null ? def : Convert.ToString(v, CultureInfo.InvariantCulture); }
        public static bool Bool(string k, bool def) { var v = Raw(k); return v is bool ? (bool)v : def; }
        public static int Int(string k, int def) { var v = Raw(k); int x; return v != null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out x) ? x : def; }
        public static Dictionary<string, object> Dict(string k) { return Raw(k) as Dictionary<string, object> ?? new Dictionary<string, object>(); }

        public static void Set(string k, object v)
        {
            D[k] = v;
            Save();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(VaultFile.DataDir);
                // relire juste avant : CoffreFort peut avoir écrit d'autres clés entre-temps
                Dictionary<string, object> disk = null;
                try { if (File.Exists(FilePath)) disk = Json.DeserializeObject(File.ReadAllText(FilePath, Encoding.UTF8)) as Dictionary<string, object>; } catch { }
                if (disk != null) foreach (var kv in disk) if (!d.ContainsKey(kv.Key)) d[kv.Key] = kv.Value;
                var tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Json.Serialize(d), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            }
            catch { }
        }
    }

    /// <summary>Copie du coffre chiffré dans un dossier synchronisé (MEGA, OneDrive…) : dernière version + une par jour (30 jours).</summary>
    public static class CloudBackup
    {
        public const string FolderName = "CoffreFort-Sauvegarde";
        public const int Keep = 30;
        public const string RestoreText = "Coffre-fort — restaurer après une panne\r\n=======================================\r\n\r\n"
            + "Ce dossier contient ton coffre CHIFFRÉ. Sans ton mot de passe maître ou ta clé de secours,\r\nil est illisible : il ne craint rien dans le cloud.\r\n\r\n"
            + "Sur le nouveau PC :\r\n1. Reconnecte ton cloud (OneDrive, Google Drive, MEGA…) pour retrouver ce dossier.\r\n"
            + "2. Installe MyDashboard (github.com/RedRiot1000/mydashboard, dernière version), ouvre « Coffre-fort ».\r\n"
            + "3. Clique « Restaurer une sauvegarde » et choisis coffre.vault (ou une version datée du dossier « versions »\r\n   si la dernière pose problème).\r\n"
            + "4. Ouvre avec ton mot de passe maître, ou « Mot de passe oublié ? » et ta clé de secours.\r\n";

        public class Cloud { public string Name, Root, Folder; }

        public static List<Cloud> Detect()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var l = new List<Cloud>();
            Action<string, string> add = (name, root) =>
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
                if (l.Any(c => string.Equals(c.Root, root, StringComparison.OrdinalIgnoreCase))) return;
                l.Add(new Cloud { Name = name, Root = root, Folder = Path.Combine(root, FolderName) });
            };
            foreach (var r in new[] { Path.Combine(home, "Documents", "MEGA"), Path.Combine(home, "MEGA"), Path.Combine(home, "MEGAsync") }) add("MEGA", r);
            add("OneDrive", Environment.GetEnvironmentVariable("OneDriveConsumer") ?? Environment.GetEnvironmentVariable("OneDrive"));
            add("OneDrive (pro)", Environment.GetEnvironmentVariable("OneDriveCommercial"));
            foreach (var letter in "DEFGHIJKLMNOPQRSTUVWXYZ")
                foreach (var n in new[] { "Mon Drive", "My Drive" })
                    try { var p = letter + @":\" + n; if (Directory.Exists(p)) { add("Google Drive", p); goto gdone; } } catch { }
            gdone:
            add("Google Drive", Path.Combine(home, "Google Drive"));
            add("Dropbox", Path.Combine(home, "Dropbox"));
            add("iCloud Drive", Path.Combine(home, "iCloudDrive"));
            return l;
        }

        static void Atomic(string path, byte[] data)
        {
            var tmp = Path.Combine(Path.GetDirectoryName(path), ".coffre-tmp-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }

        /// <summary>Copie le coffre chiffré dans folder. Lève une exception si le dossier n'est pas joignable.</summary>
        public static void Run(string vaultPath, string folder)
        {
            var versions = Path.Combine(folder, "versions");
            Directory.CreateDirectory(versions);
            var data = File.ReadAllBytes(vaultPath);
            Atomic(Path.Combine(folder, "coffre.vault"), data);
            Atomic(Path.Combine(versions, "coffre-" + DateTime.Now.ToString("yyyy-MM-dd") + ".vault"), data);
            foreach (var old in Directory.GetFiles(versions, "coffre-*.vault").OrderBy(x => x, StringComparer.Ordinal).Reverse().Skip(Keep)) File.Delete(old);
            var rt = Path.Combine(folder, "RESTAURER.txt");
            var txt = Encoding.UTF8.GetBytes(RestoreText);
            if (!File.Exists(rt) || !File.ReadAllBytes(rt).SequenceEqual(txt)) Atomic(rt, txt);
        }

        /// <summary>Met une sauvegarde en place comme coffre (s'il n'y en a pas déjà un).</summary>
        public static void Restore(string source, string vaultPath)
        {
            var text = File.ReadAllText(source, Encoding.UTF8);
            var blob = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
            if (blob == null || !blob.ContainsKey("format") || Convert.ToString(blob["format"]) != VaultFile.Format) throw new VaultError("Ce fichier n'est pas un coffre.");
            if (File.Exists(vaultPath)) throw new VaultError("Un coffre existe déjà sur ce PC.");
            Directory.CreateDirectory(Path.GetDirectoryName(vaultPath));
            File.Copy(source, vaultPath);
        }
    }
}
