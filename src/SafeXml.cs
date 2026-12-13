using System;
using System.Diagnostics;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace MyDashboard
{
    /// <summary>Lecture d'un XML qui ne vient pas de MyDashboard (mod, réponse d'une box, page web) : la partie DOCTYPE
    /// est ignorée et rien n'est jamais chargé depuis une adresse écrite dans le fichier. Sans ça, un XML piégé peut
    /// faire contacter un serveur par le PC ou lui faire lire un fichier local.</summary>
    public static class SafeXml
    {
        static XmlReaderSettings Settings() { return new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null }; }

        public static XDocument Parse(string xml, LoadOptions options = LoadOptions.None)
        {
            using (var r = XmlReader.Create(new StringReader(xml), Settings())) return XDocument.Load(r, options);
        }

        public static XDocument Load(string file, LoadOptions options = LoadOptions.None)
        {
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var r = XmlReader.Create(fs, Settings())) return XDocument.Load(r, options);
        }

        public static XElement Element(string xml) { return Parse(xml).Root; }
    }

    /// <summary>Ouvre un lien venu d'ailleurs (flux, site, service d'envoi) : seulement une vraie adresse http ou https.
    /// Donné tel quel à Windows, un texte comme « ..\..\programme.exe » ou « \\serveur\partage » serait lancé.</summary>
    public static class Links
    {
        public static bool IsWeb(string url)
        {
            Uri u;
            return !string.IsNullOrEmpty(url) && Uri.TryCreate(url.Trim(), UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) && u.Host.Length > 0;
        }

        public static bool Open(string url)
        {
            if (!IsWeb(url)) return false;
            try { Process.Start(new ProcessStartInfo(new Uri(url.Trim()).AbsoluteUri) { UseShellExecute = true }); return true; }
            catch { return false; }
        }
    }
}
