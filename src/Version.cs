using System.Reflection;

// release.ps1 change ces valeurs à chaque publication
[assembly: AssemblyVersion("0.9.6")]
[assembly: AssemblyFileVersion("0.9.6")]
[assembly: AssemblyTitle("MyDashboard")]
[assembly: AssemblyProduct("MyDashboard")]

namespace MyDashboard
{
    public static class AppInfo
    {
        public const string Version = "0.9.6";
        public const string Repo = "RedRiot1000/mydashboard";   // dépôt GitHub qui publie les mises à jour
        public const string ExeName = "MyDashboard.exe";
        /// <summary>Lien à donner à un ami : télécharge toujours la dernière version publiée.</summary>
        public const string DownloadUrl = "https://github.com/" + Repo + "/releases/latest/download/" + ExeName;
        public const string ShareMessage =
            "Je te conseille MyDashboard, un logiciel gratuit pour Windows qui regroupe plein d'outils pour le PC et les jeux.\n" +
            "Téléchargement : " + DownloadUrl + "\n" +
            "Au premier lancement, si Windows affiche un avertissement bleu : clique sur « Informations complémentaires » puis « Exécuter quand même ».";
        public static readonly string Dir = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "MyDashboard");
    }
}
