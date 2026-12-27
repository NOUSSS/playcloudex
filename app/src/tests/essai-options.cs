// Essai de la garde des actions lancées toutes seules : avec --serveur=<id>, elles ne visent que ce serveur
// (Options.ActionPermise) ; et du refus de démarrer depuis un zip pas extrait (Chemins.DansUneArchive).
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-options.exe essai-options.cs && mono /tmp/build/essai-options.exe <Cloudex.exe>
using System;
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

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
