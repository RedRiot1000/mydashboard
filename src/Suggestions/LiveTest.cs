using System;
using System.Linq;
using System.Text;
using System.IO;

namespace MyDashboard.SuggestionsApp
{
    /// <summary>
    /// --suggestions-live rapport.txt : parcours réel contre le projet Supabase intégré, avec une idée bidon
    /// effacée à la fin (pas de capture envoyée : le stockage est public).
    /// </summary>
    public static class LiveTest
    {
        public static void Run(string report)
        {
            var sb = new StringBuilder();
            int ok = 0, ko = 0;
            Action<bool, string> check = (c, what) => { if (c) ok++; else ko++; sb.AppendLine((c ? "OK   " : "ÉCHEC ") + what); };
            long id = 0;
            try
            {
                Api.NoDisk = true;
                Api.Me.ClientId = Guid.NewGuid().ToString(); Api.Me.Pseudo = "Test auto";
                check(Api.Configured, "Projet intégré : " + Api.Url);

                var l0 = Api.List();
                check(true, "Lecture de la liste : " + l0.Count + " idée(s) déjà là");

                id = Api.Add("idee", "Notes", "TEST AUTO - à effacer", "Idée de test, supprimée tout de suite.", null);
                check(id > 0, "Idée bidon postée (n° " + id + ")");
                var s = Api.List().FirstOrDefault(x => x.Id == id);
                check(s != null && s.Mine && s.Voted && s.Votes == 1 && s.Status == "nouvelle", "Elle apparaît, à moi, avec mon vote d'office");

                check(Api.ToggleVote(id) == false, "Retirer mon vote");
                check(Api.List().First(x => x.Id == id).Votes == 0, "Plus que 0 vote");
                check(Api.ToggleVote(id) == true, "Revoter");

                Api.Comment(id, "Commentaire de test");
                var cs = Api.Comments(id);
                check(cs.Count == 1 && cs[0].Mine && cs[0].Body == "Commentaire de test", "Commentaire posté et relu");
                check(Api.List().First(x => x.Id == id).Comments == 1, "Compteur de commentaires à 1");

                // un autre PC ne peut pas effacer à ma place
                var mine = Api.Me.ClientId;
                Api.Me.ClientId = Guid.NewGuid().ToString();
                check(!Api.DeleteOwnComment(cs[0].Id), "Un autre PC ne peut pas effacer mon commentaire");
                check(!Api.DeleteOwn(id), "Un autre PC ne peut pas effacer mon idée");
                check(!Api.List().First(x => x.Id == id).Mine, "Vue d'un autre PC : l'idée n'est pas « à moi »");
                Api.Me.ClientId = mine;

                // accès direct aux tables refusé
                string direct;
                try { direct = Api.RawGet("/rest/v1/suggestions?select=author_id&limit=1"); }
                catch (Exception e) { direct = "REFUS : " + e.Message; }
                check(direct.StartsWith("REFUS") || direct.Trim() == "[]", "Lecture directe de la table refusée (identifiants cachés) → " + direct);
                string direct2;
                try { direct2 = Api.RawGet("/rest/v1/votes?select=voter_id&limit=1"); }
                catch (Exception e) { direct2 = "REFUS : " + e.Message; }
                check(direct2.StartsWith("REFUS") || direct2.Trim() == "[]", "Lecture directe des votes refusée → " + direct2);

                check(Api.DeleteOwnComment(cs[0].Id), "J'efface mon commentaire");
                check(Api.DeleteOwn(id), "J'efface mon idée");
                check(!Api.List().Any(x => x.Id == id), "Elle n'est plus dans la liste");
                id = 0;
            }
            catch (Exception e) { check(false, "Erreur : " + e.Message); }
            finally
            {
                if (id > 0) try { Api.DeleteOwn(id); } catch { }
            }
            sb.Insert(0, ok + "/" + (ok + ko) + " réussis" + Environment.NewLine + Environment.NewLine);
            File.WriteAllText(report, sb.ToString(), Encoding.UTF8);
        }
    }
}
