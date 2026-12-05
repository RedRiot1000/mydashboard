using System.Reflection;

// release.ps1 change ces valeurs à chaque publication
[assembly: AssemblyVersion("0.1.9")]
[assembly: AssemblyFileVersion("0.1.9")]
[assembly: AssemblyTitle("MyDashboard")]
[assembly: AssemblyProduct("MyDashboard")]

namespace MyDashboard
{
    public static class AppInfo
    {
        public const string Version = "0.1.9";
        public const string Repo = "RedRiot1000/mydashboard";   // dépôt GitHub qui publie les mises à jour
        public const string ExeName = "MyDashboard.exe";
        public static readonly string Dir = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "MyDashboard");
    }
}
