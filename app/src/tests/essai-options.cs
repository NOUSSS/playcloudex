// Essai de la garde des actions lancées toutes seules : avec --serveur=<id>, elles ne visent que ce serveur
// (Options.ActionPermise) ; et de Cloudex.exe ouvert sans dézipper (Chemins.DansUneArchive, Arrivee).
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-options.exe essai-options.cs && mono /tmp/build/essai-options.exe <Cloudex.exe>
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;

class EssaiOptions : EssaiCommun
{
    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var options = Assembly.LoadFrom(args[0]).GetType("Cloudex.Options");
        var action = options.GetMethod("ActionPermise");
        // demande : le serveur de --serveur=<id> (null : option absente) ; affiche : celui que l'appli montre.
        Func<string, string, bool, bool> permise = (demande, affiche, majPlugins) =>
            (bool)action.Invoke(null, new object[] { demande, affiche, majPlugins });

        Cas("--serveur=test, principal affiché : refusé", !permise("test", "principal", false));
        Cas("--serveur=test, test affiché : permis", permise("test", "test", false));
        Cas("--serveur=TEST, test affiché : permis (la casse ne compte pas)", permise("TEST", "test", false));
        Cas("pas de --serveur, --auto : permis sur le serveur affiché", permise(null, "principal", false));
        Cas("pas de --serveur, --maj-plugins : refusé", !permise(null, "principal", true));
        Cas("--serveur=test, test affiché, --maj-plugins : permis", permise("test", "test", true));
        Cas("--serveur=test, principal affiché, --maj-plugins : refusé", !permise("test", "principal", true));

        var archive = Assembly.LoadFrom(args[0]).GetType("Cloudex.Chemins").GetMethod("DansUneArchive");
        const string temp = @"C:\Users\Zoe\AppData\Local\Temp\";
        Func<string, bool> dedans = d => (bool)archive.Invoke(null, new object[] { d, temp });
        foreach (var d in new[] { @"Rar$EXa12345.6789\Cloudex", "7zO4A2B1C3D", @"Temp1_Cloudex.zip\Cloudex", @"3f0c_Cloudex.zip.b1c\Cloudex" })
            Cas("ouvert dans le zip, " + d + " : refusé", dedans(temp + d));
        foreach (var d in new[] { @"C:\Users\Zoe\Documents\Cloudex", @"C:\Users\Zoe\Downloads\Cloudex.zip\Cloudex", temp + "essai-cloudex", temp.TrimEnd('\\') })
            Cas("dossier extrait, " + d + " : permis", !dedans(d));

        var arrivee = Assembly.LoadFrom(args[0]).GetType("Cloudex.Arrivee");
        string la = Path.Combine(Path.GetTempPath(), "essai-arrivee-" + Guid.NewGuid().ToString("N")), exe = Path.Combine(la, "sorti.exe");
        Directory.CreateDirectory(Path.Combine(la, "recus"));
        File.WriteAllText(exe, "exe 1");
        const string A = "https://cloudex-serveurs.x.workers.dev", B = "https://cloudex.b.workers.dev";
        Action<string, string, string> zipper = (nom, contenu, cloud) =>
        {
            using (var z = ZipFile.Open(Path.Combine(la, "recus", nom), ZipArchiveMode.Create))
                foreach (var f in new[] { new[] { "Cloudex.exe", contenu }, new[] { "app/connexion.txt", "url=" + cloud }, new[] { "app/invitation.txt", "CODE-" + nom }, new[] { "app/ui/index.html", "" },
                    new[] { "app/bin/WebView2Loader.dll", "" }, new[] { "app/bin/Microsoft.Web.WebView2.Core.dll", "" }, new[] { "app/bin/Microsoft.Web.WebView2.WinForms.dll", "" } })
                    using (var l = new StreamWriter(z.CreateEntry("Cloudex/" + f[0]).Open())) l.Write(f[1]);
        };
        zipper("Cloudex.zip", "exe 1", A); zipper("Cloudex (1).zip", "exe 2", A + "/"); zipper("Cloudex (2).zip", "exe 1", B);
        File.SetLastWriteTimeUtc(Path.Combine(la, "recus", "Cloudex.zip"), DateTime.UtcNow.AddDays(-1));
        Func<string, string> trouver = e => Path.GetFileName((string)arrivee.GetMethod("Trouver").Invoke(null, new object[] { e, new[] { Path.Combine(la, "absent"), Path.Combine(la, "recus") } }));
        Func<string, string, string[]> ranger = (zip, installe) => (string[])arrivee.GetMethod("Ranger").Invoke(null, new object[] { Path.Combine(la, "recus", zip), Path.Combine(la, "Cloudex"), installe });
        Func<string, string> invitation = racine => File.ReadAllText(Path.Combine(racine, "app", "invitation.txt"));
        Cas("zip retrouvé : le même exe dedans, le plus récent", trouver(exe) == "Cloudex (2).zip");
        Directory.CreateDirectory(Path.Combine(la, "Temp1_Cloudex.zip")); File.Copy(exe, Path.Combine(la, "Temp1_Cloudex.zip", "Cloudex.exe"));
        Cas("zip retrouvé : celui que nomme le dossier temporaire", trouver(Path.Combine(la, "Temp1_Cloudex.zip", "Cloudex.exe")) == "Cloudex.zip");
        string a = ranger("Cloudex.zip", exe)[0], chezA = Path.GetDirectoryName(a), dll = Path.Combine(chezA, "app", "bin", "WebView2Loader.dll");   // exe : seul dans son dossier, pas une installation
        var encore = ranger("Cloudex (1).zip", a);
        Cas("rangé une fois ; un autre zip du même cloud ne donne que son invitation", chezA == Path.Combine(la, "Cloudex") && a == encore[0] && encore[1] == "" && File.ReadAllText(a) == "exe 1" && invitation(chezA) == "CODE-Cloudex (1).zip");
        File.Delete(dll); File.WriteAllText(Path.Combine(chezA, "app", "moi.json"), "à garder");
        ranger("Cloudex.zip", null);
        Cas("installation abîmée : ce qui manque revient, le reste ne bouge pas", File.Exists(dll) && File.ReadAllText(Path.Combine(chezA, "app", "moi.json")) == "à garder");
        string b = Path.GetDirectoryName(ranger("Cloudex (2).zip", a)[0]);
        Cas("un autre cloud : son dossier à lui, l'ancien intact", b != chezA && invitation(b) == "CODE-Cloudex (2).zip" && invitation(chezA) == "CODE-Cloudex.zip" && !Directory.GetDirectories(la, "*.partiel").Any());
        Directory.Delete(b, true); Directory.CreateDirectory(Path.Combine(chezA, "groupes", "b", "app")); File.WriteAllText(Path.Combine(chezA, "groupes", "b", "app", "connexion.txt"), "url=" + B);
        var groupe = ranger("Cloudex (2).zip", null);
        Cas("un cloud déjà suivi dans un groupe : l'invitation va à ce groupe", groupe[0] == a && groupe[1] == "b" && invitation(Path.Combine(chezA, "groupes", "b")) == "CODE-Cloudex (2).zip" && !Directory.Exists(b));
        Directory.Delete(la, true);

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
