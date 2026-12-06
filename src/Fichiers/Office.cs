using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace MyDashboard.FichiersApp
{
    /// <summary>
    /// Conversion des documents (Word, Excel, PowerPoint, PDF, formats LibreOffice) par LibreOffice, sans fenêtre.
    /// LibreOffice est gratuit ; s'il manque, il est installé une fois par le catalogue de Windows (winget).
    /// </summary>
    public static class Office
    {
        public const string WingetId = "TheDocumentFoundation.LibreOffice";

        /// <summary>Le programme de LibreOffice qui convertit, ou null s'il n'est pas installé.</summary>
        public static string Soffice()
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var k = b.OpenSubKey(@"SOFTWARE\LibreOffice\UNO\InstallPath"))
                    {
                        var p = k == null ? null : k.GetValue(null) as string;
                        if (!string.IsNullOrEmpty(p) && File.Exists(Path.Combine(p, "soffice.exe"))) return Path.Combine(p, "soffice.exe");
                    }
                }
                catch { }
            }
            foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs") })
            {
                if (string.IsNullOrEmpty(pf)) continue;
                var p = Path.Combine(pf, "LibreOffice", "program", "soffice.exe");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        public static bool Ready { get { return Soffice() != null; } }

        /// <summary>Installe LibreOffice (environ 350 Mo ; Windows demande l'autorisation). Lève une exception en cas d'échec.</summary>
        public static void Install(Action<string> status, Func<bool> cancelled)
        {
            status("Installation de LibreOffice (environ 350 Mo, une seule fois)… Windows va demander l'autorisation");
            var psi = new ProcessStartInfo("winget", "install --id " + WingetId + " -e --silent --accept-package-agreements --accept-source-agreements --disable-interactivity")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            Process p;
            try { p = Process.Start(psi); }
            catch { throw new Exception("le catalogue de Windows (winget) est introuvable : installe LibreOffice depuis libreoffice.org"); }
            p.OutputDataReceived += (s, e) => { };
            p.ErrorDataReceived += (s, e) => { };
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            var until = DateTime.Now.AddMinutes(30);
            while (!p.WaitForExit(500))
            {
                if (cancelled()) { try { p.Kill(); } catch { } throw new OperationCanceledException(); }
                if (DateTime.Now > until) { try { p.Kill(); } catch { } throw new Exception("l'installation de LibreOffice prend trop de temps"); }
            }
            if (!Ready) throw new Exception("LibreOffice ne s'est pas installé (autorisation refusée ?)");
        }

        /// <summary>Filtre d'export de LibreOffice pour chaque format de sortie.</summary>
        static string Filter(string ext)
        {
            switch (ext)
            {
                case "pdf": return "pdf";
                case "docx": return "docx:\"MS Word 2007 XML\"";
                case "doc": return "doc:\"MS Word 97\"";
                case "odt": return "odt";
                case "rtf": return "rtf";
                case "txt": return "txt:\"Text (encoded)\":UTF8";
                case "xlsx": return "xlsx:\"Calc MS Excel 2007 XML\"";
                case "xls": return "xls:\"MS Excel 97\"";
                case "ods": return "ods";
                // point-virgule et UTF-8 : s'ouvre bien dans un Excel français
                case "csv": return "csv:\"Text - txt - csv (StarCalc)\":59,34,76,1";
                case "pptx": return "pptx:\"Impress MS PowerPoint 2007 XML\"";
                case "ppt": return "ppt:\"MS PowerPoint 97\"";
                case "odp": return "odp";
                default: return ext;
            }
        }

        static bool IsUtf8(string file)
        {
            try
            {
                var b = File.ReadAllBytes(file);
                if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return true;
                if (!b.Any(x => x >= 0x80)) return false;   // que de l'ASCII : rien à préciser
                new System.Text.UTF8Encoding(false, true).GetString(b);
                return true;
            }
            catch { return false; }
        }

        /// <summary>Convertit src en dst (format donné par ext). Lève une exception en cas d'échec.</summary>
        public static void Convert(string src, string dst, string ext, Func<bool> cancelled)
        {
            var exe = Soffice();
            if (exe == null) throw new Exception("LibreOffice n'est pas installé");
            var work = Path.Combine(Path.GetTempPath(), "md-office-" + Guid.NewGuid().ToString("N").Substring(0, 10));
            var outDir = Path.Combine(work, "sortie");
            Directory.CreateDirectory(outDir);
            try
            {
                // une copie au nom simple : les noms à accents ou à virgules gênent parfois LibreOffice
                var input = Path.Combine(work, "document" + Path.GetExtension(src).ToLowerInvariant());
                File.Copy(src, input);
                // un profil à part : marche même si LibreOffice est déjà ouvert à côté
                var profile = new Uri(Path.Combine(work, "profil")).AbsoluteUri;
                var srcExt = Path.GetExtension(src).ToLowerInvariant();
                bool fromPdf = srcExt == ".pdf";
                // un .txt en UTF-8 sans signature serait lu comme de l'ancien Windows : les accents s'abîmeraient
                bool utf8Txt = srcExt == ".txt" && IsUtf8(input);
                var args = "-env:UserInstallation=" + profile + " --headless --norestore --nolockcheck --nodefault --nologo"
                    + (fromPdf && ext != "pdf" ? " --infilter=writer_pdf_import" : "")
                    + (utf8Txt ? " \"--infilter=Text (encoded):UTF8\"" : "")
                    + " --convert-to " + Filter(ext) + " --outdir \"" + outDir + "\" \"" + input + "\"";
                var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                string err = "";
                using (var p = Process.Start(psi))
                {
                    p.OutputDataReceived += (s, e) => { };
                    p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) err = e.Data; };
                    p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    var until = DateTime.Now.AddMinutes(10);
                    while (!p.WaitForExit(300))
                    {
                        if (cancelled()) { try { p.Kill(); } catch { } throw new OperationCanceledException(); }
                        if (DateTime.Now > until) { try { p.Kill(); } catch { } throw new Exception("LibreOffice ne répond plus"); }
                    }
                }
                var made = Directory.GetFiles(outDir).FirstOrDefault();
                if (made == null || new FileInfo(made).Length == 0)
                    throw new Exception(err.Length > 0 && err.Length < 160 ? "LibreOffice : " + err : "LibreOffice n'a pas su convertir ce fichier dans ce format");
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(made, dst);
            }
            finally
            {
                for (int i = 0; i < 5; i++) { try { if (Directory.Exists(work)) Directory.Delete(work, true); break; } catch { Thread.Sleep(300); } }
            }
        }
    }
}
