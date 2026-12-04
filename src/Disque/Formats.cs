using System;
using System.Collections.Generic;
using System.Globalization;

namespace MyDashboard.DisqueApp
{
    static class Fmt
    {
        static readonly CultureInfo Fr = new CultureInfo("fr-FR");

        public static string Size(long b)
        {
            if (b < 0) b = 0;
            if (b >= 1L << 40) return (b / (double)(1L << 40)).ToString("0.00", Fr) + " To";
            if (b >= 1L << 30) return (b / (double)(1L << 30)).ToString("0.0", Fr) + " Go";
            if (b >= 1L << 20) return (b / (double)(1L << 20)).ToString("0", Fr) + " Mo";
            if (b >= 1L << 10) return (b / (double)(1L << 10)).ToString("0", Fr) + " Ko";
            return b + " o";
        }

        public static string Num(long n) { return n.ToString("N0", Fr); }

        public static string Pct(long part, long total)
        {
            if (total <= 0) return "";
            return (part * 100.0 / total).ToString("0.0", Fr) + " %";
        }
    }

    static class FileTypes
    {
        static readonly Dictionary<string, string> Map = new Dictionary<string, string>();

        static void Add(string desc, params string[] exts) { foreach (var e in exts) Map[e] = desc; }

        static FileTypes()
        {
            Add("Vidéo", ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".m4v", ".webm", ".ts", ".flv", ".mpg", ".mpeg", ".m2ts");
            Add("Photo / image", ".jpg", ".jpeg", ".png", ".heic", ".gif", ".bmp", ".webp", ".tif", ".tiff", ".raw", ".cr2", ".nef", ".arw", ".psd");
            Add("Musique / son", ".mp3", ".flac", ".wav", ".m4a", ".aac", ".ogg", ".wma", ".opus");
            Add("Image de disque (souvent un installeur)", ".iso", ".img", ".esd", ".wim");
            Add("Archive compressée", ".zip", ".rar", ".7z", ".tar", ".gz", ".cab");
            Add("Programme / installeur", ".exe", ".msi", ".msp", ".msix", ".appx", ".appxbundle", ".msixbundle");
            Add("Composant de programme", ".dll", ".so", ".node", ".pyd", ".jar");
            Add("Fichier système Windows", ".sys", ".mui", ".cat", ".manifest");
            Add("Données de jeu", ".pak", ".vpk", ".bundle", ".assets", ".resource", ".forge", ".bik", ".bk2", ".ucas", ".utoc", ".rpf", ".big", ".dat", ".arc", ".wad", ".bsa", ".ba2", ".ff", ".xp3", ".pck", ".blob", ".gma", ".bin");
            Add("Cache de shaders (carte graphique)", ".nvph", ".nvph_c", ".vtex_c");
            Add("Disque virtuel (WSL, Docker, VM)", ".vhdx", ".vhd", ".avhdx", ".vmdk", ".vdi", ".qcow2");
            Add("Vidage mémoire (plantage)", ".dmp", ".hdmp", ".mdmp");
            Add("Journal (log)", ".log", ".etl", ".evtx");
            Add("Fichier temporaire", ".tmp", ".temp", ".crdownload", ".part", ".partial");
            Add("Sauvegarde", ".bak", ".old", ".backup");
            Add("Boîte mail Outlook", ".pst", ".ost");
            Add("Document", ".pdf", ".docx", ".doc", ".xlsx", ".xls", ".pptx", ".ppt", ".odt", ".txt");
            Add("Base de données / cache", ".db", ".sqlite", ".ldb", ".edb", ".idx");
            Add("Modèle d'IA", ".safetensors", ".ckpt", ".gguf", ".onnx", ".pt", ".pth");
        }

        public static string Describe(string ext)
        {
            string d;
            return Map.TryGetValue(ext, out d) ? d : "";
        }
    }
}
