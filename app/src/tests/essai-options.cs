// Essai de la garde des actions lancées toutes seules (--auto, --synchro-seule, --maj-plugins) :
// avec --serveur=<id>, elles ne visent que ce serveur (Options.ActionPermise, Cloudex.cs). Sur
// l'exe compilé par mcs : aucune fenêtre, aucun réseau, aucun fichier touché.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-options.exe essai-options.cs && mono /tmp/build/essai-options.exe <Cloudex.exe>
using System;
using System.Reflection;
using System.Text;

static class EssaiOptions
{
    static int ok, ko;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var options = Assembly.LoadFrom(args[0]).GetType("SurvieGifi.Options");
        var action = options == null ? null : options.GetMethod("ActionPermise");
        if (action == null)
        {
            Console.WriteLine("ECHEC Options.ActionPermise n'existe pas");
            return 1;
        }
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

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
