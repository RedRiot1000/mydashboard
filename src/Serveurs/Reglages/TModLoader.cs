namespace MyDashboard.ServeursApp
{
    public static partial class SettingsData
    {
        // tModLoader lit le même fichier de config que le serveur Terraria officiel.
        static void Game_tmodloader(SetBuilder b)
        {
            Game_terraria(b);
        }
    }
}
