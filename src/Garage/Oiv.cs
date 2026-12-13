using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.XPath;

namespace MyDashboard.GarageApp
{
    /// Une modification à l'intérieur d'une archive du jeu (ou d'un fichier texte du jeu).
    public class Patch
    {
        public string Archive { get; set; }       // archive sur disque (relatif au jeu), ex. mods\update\update.rpf ; ou le fichier lui-même si Inner est vide
        public List<string> Nested { get; set; }  // archives imbriquées, ex. x64\levels\gta5\vehicles.rpf
        public string Inner { get; set; }         // fichier dans l'archive la plus profonde
        public string Op { get; set; }            // put, delete, xml, text
        public string Blob { get; set; }          // put : fichier rangé dans la bibliothèque (relatif à store\<id>)
        public string Ops { get; set; }           // xml / text : l'élément d'opérations OIV
        public bool Create { get; set; }
        public Patch() { Nested = new List<string>(); }

        public string Key { get { return (Archive + "|" + string.Join("|", Nested) + "|" + (Inner ?? "")).ToLowerInvariant(); } }
        public string Label
        {
            get
            {
                var a = Path.GetFileName(Archive);
                foreach (var n in Nested) a += " › " + Path.GetFileName(n);
                return (Inner == null ? Archive : a + " › " + Inner) + "  (" + (Op == "put" ? "ajout/remplacement" : Op == "delete" ? "suppression" : Op == "xml" ? "modif. XML" : "modif. texte") + ")";
            }
        }
    }

    public class PatchBase
    {
        public string Key { get; set; }
        public bool Exists { get; set; }
        public string File { get; set; }
        public List<string> Applied { get; set; }   // mods dont les modifs étaient appliquées à la dernière écriture
    }

    public class OivPackage
    {
        public string Name = "", Version = "", Author = "", Description = "";
        public List<KeyValuePair<string, string>> DiskFiles = new List<KeyValuePair<string, string>>();  // source -> destination
        public List<Patch> Patches = new List<Patch>();                                                  // Blob = chemin complet de la source
        public List<string> Warnings = new List<string>();
    }

    public static class Oiv
    {
        static readonly Regex VanillaArchive = new Regex(@"^(x64[a-z]|common)\.rpf$", RegexOptions.IgnoreCase);

        /// Où OpenIV (mode « dossier mods ») place un chemin du jeu.
        public static string MapDisk(string target)
        {
            var t = target.Replace('/', '\\').Trim().Trim('\\');
            if (t.StartsWith("mods\\", StringComparison.OrdinalIgnoreCase)) return t;
            var top = t.Split('\\')[0];
            if (top.Equals("update", StringComparison.OrdinalIgnoreCase) || top.Equals("x64", StringComparison.OrdinalIgnoreCase) || VanillaArchive.IsMatch(t))
                return "mods\\" + t;
            return t;
        }

        public static OivPackage Load(string oivFile, string workDir)
        {
            Directory.CreateDirectory(workDir);
            System.IO.Compression.ZipFile.ExtractToDirectory(oivFile, workDir);
            var asm = Path.Combine(workDir, "assembly.xml");
            // (Inside : voir plus bas) le paquet ne peut désigner que ses propres fichiers
            if (!File.Exists(asm)) throw new GarageException("Ce .oiv ne contient pas d'assembly.xml.");
            var doc = SafeXml.Load(asm);
            var root = doc.Root;
            var pkg = new OivPackage();
            var meta = Child(root, "metadata");
            if (meta != null)
            {
                pkg.Name = Text(Child(meta, "name"));
                var v = Child(meta, "version");
                if (v != null) pkg.Version = (Text(Child(v, "major")) + "." + Text(Child(v, "minor")) + " " + Text(Child(v, "tag"))).Trim(' ', '.');
                var au = Child(meta, "author");
                if (au != null) pkg.Author = Text(Child(au, "displayName"));
                pkg.Description = Text(Child(meta, "description"));
            }
            var ver = (string)root.Attribute("version") ?? "";
            if (ver.Length > 0 && !ver.StartsWith("2")) pkg.Warnings.Add("Format OIV " + ver + " : seule la version 2.x est connue, vérifie le résultat.");
            var content = Child(root, "content");
            if (content == null) throw new GarageException("Ce .oiv n'a pas de section <content>.");
            Walk(content, null, new List<string>(), Path.Combine(workDir, "content"), pkg);
            return pkg;
        }

        static XElement Child(XElement e, string name) { return e.Elements().FirstOrDefault(x => x.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase)); }
        static string Text(XElement e) { return e == null ? "" : e.Value.Trim(); }
        static bool Flag(XElement e, string attr)
        {
            var a = e.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase));
            return a != null && a.Value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        static string Attr(XElement e, string attr)
        {
            var a = e.Attributes().FirstOrDefault(x => x.Name.LocalName.Equals(attr, StringComparison.OrdinalIgnoreCase));
            return a == null ? null : a.Value;
        }
        static string Clean(string p) { return (p ?? "").Replace('/', '\\').Trim().Trim('\\'); }

        /// <summary>Le chemin reste-t-il dans le dossier donné (pas de « ..\ » ni de chemin absolu qui en sort) ?</summary>
        public static bool Inside(string path, string dir)
        {
            try
            {
                string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
                return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        static void Walk(XElement parent, string archive, List<string> nested, string contentDir, OivPackage pkg)
        {
            foreach (var el in parent.Elements())
            {
                var kind = el.Name.LocalName.ToLowerInvariant();
                switch (kind)
                {
                    case "add":
                        {
                            var src = Path.Combine(contentDir, Clean(Attr(el, "source")));
                            if (!Inside(src, contentDir)) { pkg.Warnings.Add("Fichier refusé (hors du paquet) : " + Attr(el, "source")); break; }
                            var target = Clean(el.Value);
                            if (!File.Exists(src)) { pkg.Warnings.Add("Fichier manquant dans le paquet : " + Attr(el, "source")); break; }
                            if (archive == null) pkg.DiskFiles.Add(new KeyValuePair<string, string>(src, MapDisk(target)));
                            else pkg.Patches.Add(new Patch { Archive = archive, Nested = nested.ToList(), Inner = target, Op = "put", Blob = src });
                            break;
                        }
                    case "delete":
                        if (archive == null) pkg.Warnings.Add("Suppression d'un fichier du jeu ignorée : " + el.Value.Trim());
                        else pkg.Patches.Add(new Patch { Archive = archive, Nested = nested.ToList(), Inner = Clean(el.Value), Op = "delete" });
                        break;
                    case "archive":
                        {
                            var path = Clean(Attr(el, "path"));
                            var type = Attr(el, "type");
                            if (type != null && !type.Equals("RPF7", StringComparison.OrdinalIgnoreCase)) { pkg.Warnings.Add("Archive de type " + type + " ignorée : " + path); break; }
                            int before = pkg.Patches.Count;
                            if (archive == null) Walk(el, MapDisk(path), new List<string>(), contentDir, pkg);
                            else Walk(el, archive, nested.Concat(new[] { path }).ToList(), contentDir, pkg);
                            if (Flag(el, "createIfNotExist"))
                                for (int i = before; i < pkg.Patches.Count; i++) pkg.Patches[i].Create = true;
                            break;
                        }
                    case "xml":
                    case "text":
                        {
                            var path = Clean(Attr(el, "path"));
                            var p = new Patch { Op = kind, Ops = el.ToString(), Create = Flag(el, "createIfNotExist"), Nested = nested.ToList() };
                            if (archive == null) { p.Archive = MapDisk(path); p.Inner = null; }
                            else { p.Archive = archive; p.Inner = path; }
                            pkg.Patches.Add(p);
                            break;
                        }
                    default:
                        pkg.Warnings.Add("Opération OIV inconnue ignorée : <" + el.Name.LocalName + ">");
                        break;
                }
            }
        }

        // ------------------------------------------------------------- application d'une opération

        /// Applique une opération à un contenu (null = fichier absent). Renvoie null pour « supprimer ».
        public static byte[] Apply(Patch p, byte[] current, Func<string, byte[]> readBlob)
        {
            switch (p.Op)
            {
                case "put": return readBlob(p.Blob);
                case "delete": return null;
                case "xml": return ApplyXml(p, current);
                case "text": return ApplyText(p, current);
            }
            throw new GarageException("Opération inconnue : " + p.Op);
        }

        static string Decode(byte[] b)
        {
            if (b == null) return "";
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            return Encoding.UTF8.GetString(b);
        }

        static byte[] ApplyXml(Patch p, byte[] current)
        {
            if (current == null && !p.Create) throw new GarageException("Fichier introuvable pour la modif. XML : " + (p.Inner ?? p.Archive));
            var ops = SafeXml.Element(p.Ops);
            var text = Decode(current);
            XDocument doc = text.Trim().Length == 0 ? new XDocument() : SafeXml.Parse(text, LoadOptions.PreserveWhitespace);
            foreach (var op in ops.Elements())
            {
                var kind = op.Name.LocalName.ToLowerInvariant();
                var xpath = Attr(op, "xpath");
                if (xpath == null) throw new GarageException("Modif. XML sans xpath dans " + (p.Inner ?? p.Archive));
                var targets = doc.XPathSelectElements(xpath).ToList();
                var nodes = op.Nodes().Where(n => !(n is XText) || ((XText)n).Value.Trim().Length > 0).ToList();
                foreach (var t in targets)
                {
                    var clones = nodes.Select(n => n is XElement ? (object)new XElement((XElement)n) : n is XText ? (object)new XText(((XText)n).Value) : n.ToString()).ToArray();
                    switch (kind)
                    {
                        case "add":
                            if ((Attr(op, "append") ?? "Last").Equals("First", StringComparison.OrdinalIgnoreCase)) t.AddFirst(clones);
                            else
                            {
                                // garde l'indentation de la liste : insère avant le dernier retour à la ligne
                                var last = t.LastNode as XText;
                                if (last != null && last.Value.Trim().Length == 0 && t.Elements().Any())
                                {
                                    var indent = t.Elements().Last().PreviousNode as XText;
                                    foreach (var c in clones) { if (indent != null) last.AddBeforeSelf(new XText(indent.Value)); last.AddBeforeSelf(c); }
                                }
                                else t.Add(clones);
                            }
                            break;
                        case "replace": t.ReplaceWith(clones); break;
                        case "remove": t.Remove(); break;
                        case "insert":
                            if ((Attr(op, "where") ?? "After").Equals("Before", StringComparison.OrdinalIgnoreCase)) t.AddBeforeSelf(clones); else t.AddAfterSelf(clones);
                            break;
                        default: throw new GarageException("Modif. XML inconnue : <" + op.Name.LocalName + ">");
                    }
                }
            }
            var res = Encoding.UTF8.GetBytes(Serialize(text, doc));
            if (current != null && current.Length >= 3 && current[0] == 0xEF && current[1] == 0xBB && current[2] == 0xBF)
                res = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(res).ToArray();
            return res;
        }

        static string Mask(string m) { return "^" + Regex.Escape(m).Replace(@"\*", ".*").Replace(@"\?", ".") + "$"; }

        /// Test d'une ligne selon la condition OIV (Equal par défaut, Mask = jokers * et ?).
        static bool LineMatch(string line, string pattern, string condition)
        {
            if (pattern == null) return false;
            var l = line.Trim(); var pt = pattern.Trim();
            switch ((condition ?? "Equal").ToLowerInvariant())
            {
                case "mask":
                    return Regex.IsMatch(line, Mask(pattern), RegexOptions.Singleline)
                        || Regex.IsMatch(l, Mask(pt), RegexOptions.Singleline);
                case "contains": return line.Contains(pt);
                case "startwith": case "startswith": return l.StartsWith(pt, StringComparison.Ordinal);
                case "endwith": case "endswith": return l.EndsWith(pt, StringComparison.Ordinal);
                default: return l == pt;
            }
        }

        static List<string> Lines(string text, out string nl, out bool trailing)
        {
            nl = text.Contains("\r\n") || text.Length == 0 ? "\r\n" : "\n";
            var lines = text.Length == 0 ? new List<string>() : Regex.Split(text, "\r?\n").ToList();
            trailing = lines.Count > 0 && lines[lines.Count - 1] == "";
            if (trailing) lines.RemoveAt(lines.Count - 1);
            return lines;
        }

        static byte[] ApplyText(Patch p, byte[] current)
        {
            if (current == null && !p.Create) throw new GarageException("Fichier introuvable pour la modif. texte : " + (p.Inner ?? p.Archive));
            string nl; bool trailing;
            var lines = Lines(Decode(current), out nl, out trailing);
            var ops = SafeXml.Element(p.Ops);
            foreach (var op in ops.Elements())
            {
                var kind = op.Name.LocalName.ToLowerInvariant();
                var val = op.Value;
                var anchor = Attr(op, "line");
                var cond = Attr(op, "condition");
                switch (kind)
                {
                    case "add": lines.Add(val); break;
                    case "delete": lines.RemoveAll(l => LineMatch(l, anchor ?? val, cond)); break;
                    case "replace":
                        for (int i = 0; i < lines.Count; i++) if (LineMatch(lines[i], anchor, cond)) lines[i] = val;
                        break;
                    case "insert":
                        {
                            bool before = (Attr(op, "where") ?? "After").Equals("Before", StringComparison.OrdinalIgnoreCase);
                            for (int i = 0; i < lines.Count; i++)
                                if (LineMatch(lines[i], anchor, cond)) { lines.Insert(before ? i : i + 1, val); i++; }
                            break;
                        }
                    default: throw new GarageException("Modif. texte inconnue : <" + op.Name.LocalName + ">");
                }
            }
            return Encoding.UTF8.GetBytes(string.Join(nl, lines) + (trailing ? nl : ""));
        }

        /// Défait au mieux une modif sur un contenu modifié par ailleurs (sert à retrouver « l'origine » après une modif externe).
        public static byte[] Unapply(Patch p, byte[] content, byte[] oldBase, Func<string, byte[]> readBlob)
        {
            try
            {
                switch (p.Op)
                {
                    case "put":
                        { var blob = readBlob(p.Blob); return content != null && content.SequenceEqual(blob) ? oldBase : content; }
                    case "delete":
                        return content == null ? oldBase : content;
                    case "text":
                        {
                            if (content == null) return null;
                            string nl; bool trailing;
                            var lines = Lines(Decode(content), out nl, out trailing);
                            foreach (var op in SafeXml.Element(p.Ops).Elements())
                            {
                                var kind = op.Name.LocalName.ToLowerInvariant();
                                if (kind != "insert" && kind != "add") continue;
                                int i = lines.FindIndex(l => l == op.Value);
                                if (i < 0) i = lines.FindIndex(l => l.Trim() == op.Value.Trim());
                                if (i >= 0) lines.RemoveAt(i);
                            }
                            return Encoding.UTF8.GetBytes(string.Join(nl, lines) + (trailing ? nl : ""));
                        }
                    case "xml":
                        {
                            if (content == null) return null;
                            var text = Decode(content);
                            var doc = SafeXml.Parse(text, LoadOptions.PreserveWhitespace);
                            foreach (var op in SafeXml.Element(p.Ops).Elements().Where(o => o.Name.LocalName.Equals("add", StringComparison.OrdinalIgnoreCase)))
                            {
                                var xpath = Attr(op, "xpath");
                                if (xpath == null) continue;
                                foreach (var t in doc.XPathSelectElements(xpath).ToList())
                                    foreach (var added in op.Elements())
                                    {
                                        var hit = t.Elements().FirstOrDefault(e => XNode.DeepEquals(Normalize(e), Normalize(added)));
                                        if (hit == null) continue;
                                        var ws = hit.PreviousNode as XText;
                                        if (ws != null && ws.Value.Trim().Length == 0) ws.Remove();
                                        hit.Remove();
                                    }
                            }
                            var res = Encoding.UTF8.GetBytes(Serialize(text, doc));
                            if (content.Length >= 3 && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF) res = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(res).ToArray();
                            return res;
                        }
                }
            }
            catch { }
            return content;
        }

        static XElement Normalize(XElement e)
        {
            var c = new XElement(e);
            foreach (var t in c.DescendantNodesAndSelf().OfType<XText>().ToList())
                if (t.Value.Trim().Length == 0) t.Remove(); else t.Value = t.Value.Trim();
            return c;
        }

        /// Patch « ajouter ce pack DLC à dlclist.xml » (véhicules add-on livrés en dlc.rpf).
        /// Réécrit le document en gardant tel quel tout ce qui entoure l'élément racine (déclaration, lignes vides).
        static string Serialize(string original, XDocument doc)
        {
            if (doc.Root == null) return original;
            var body = doc.Root.ToString(SaveOptions.DisableFormatting);
            var name = doc.Root.Name.LocalName;
            int start = original.IndexOf("<" + name, StringComparison.Ordinal);
            var close = "</" + name + ">";
            int end = original.LastIndexOf(close, StringComparison.Ordinal);
            if (start >= 0 && end > start) return original.Substring(0, start) + body + original.Substring(end + close.Length);
            var sb = new StringBuilder();
            if (doc.Declaration != null) sb.Append(doc.Declaration).Append("\r\n");
            return sb.Append(body).ToString();
        }

        /// Les packs déclarés dans dlclist.xml (texte exact entre dlcpacks:/ et /).
        public static List<string> DlcListPacks(byte[] dlclist)
        {
            var doc = SafeXml.Parse(Decode(dlclist));
            return doc.Descendants().Where(e => e.Name.LocalName == "Item").Select(e => e.Value.Trim())
                .Where(v => v.StartsWith("dlcpacks:/", StringComparison.OrdinalIgnoreCase)).Select(v => v.Substring(10).Trim('/')).ToList();
        }

        /// Retire la ligne d'un pack de dlclist.xml en gardant la mise en forme.
        public static byte[] RemoveDlcPack(byte[] dlclist, string pack)
        {
            var doc = SafeXml.Parse(Decode(dlclist), LoadOptions.PreserveWhitespace);
            foreach (var e in doc.Descendants().Where(x => x.Name.LocalName == "Item" && x.Value.Trim().Trim('/').Equals("dlcpacks:/" + pack, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                var ws = e.PreviousNode as XText;
                if (ws != null && ws.Value.Trim().Length == 0) ws.Remove();
                e.Remove();
            }
            var res = Encoding.UTF8.GetBytes(Serialize(Decode(dlclist), doc));
            if (dlclist.Length >= 3 && dlclist[0] == 0xEF && dlclist[1] == 0xBB && dlclist[2] == 0xBF) res = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(res).ToArray();
            return res;
        }

        public static Patch DlcListPatch(string packName)
        {
            var ops = new XElement("xml", new XAttribute("path", @"common\data\dlclist.xml"),
                new XElement("add", new XAttribute("xpath", "/SMandatoryPacksData/Paths"), new XElement("Item", "dlcpacks:/" + packName + "/")));
            return new Patch { Archive = @"mods\update\update.rpf", Inner = @"common\data\dlclist.xml", Op = "xml", Ops = ops.ToString() };
        }
    }
}
