// Essai de MondeMinecraft (Cloudex.cs) : quels fichiers un retour à une sauvegarde remplace, pour un
// serveur d'aujourd'hui (tout dans world/) et pour un serveur d'avant Minecraft 26.1 (Nether et End
// dans world_nether/ et world_the_end/). Sur l'exe compilé par mcs : ni fenêtre, ni réseau, ni fichier.
// Usage : mcs -codepage:utf8 -out:/tmp/build/essai-monde-minecraft.exe essai-monde-minecraft.cs && mono /tmp/build/essai-monde-minecraft.exe <Cloudex.exe>
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;

static class EssaiMondeMinecraft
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
        var type = Assembly.LoadFrom(args[0]).GetType("SurvieGifi.MondeMinecraft");
        var methode = type == null ? null : type.GetMethod("Remis");
        if (methode == null)
        {
            Console.WriteLine("ECHEC la classe MondeMinecraft et sa fonction Remis n'existent pas");
            return 1;
        }
        Func<string, IEnumerable<string>, bool> remis = (f, s) => (bool)methode.Invoke(null, new object[] { f, s });

        // Le retour tel que le fait RevenirEtapes : on garde du monde actuel ce qui n'est pas remis,
        // puis on prend dans la sauvegarde ce qui l'est.
        Func<string[], string[], string[]> retour = (actuel, sauvegarde) =>
            actuel.Where(f => !remis(f, sauvegarde)).Select(f => "actuel:" + f)
                .Concat(sauvegarde.Where(f => remis(f, sauvegarde)).Select(f => "sauvegarde:" + f)).OrderBy(f => f).ToArray();
        Func<string[], string[], bool> pareil = (a, b) => a.SequenceEqual(b.OrderBy(f => f));

        string[] moderne = { "world/level.dat", "world/dimensions/minecraft/the_nether/region/r.0.0.mca", "server.properties", "plugins/Geyser-Spigot.jar" };
        Cas("serveur d'aujourd'hui : world/ vient de la sauvegarde, le reste ne bouge pas",
            pareil(retour(moderne, new[] { "world/level.dat", "world/dimensions/minecraft/the_nether/region/r.0.0.mca", "server.properties" }),
                new[] { "sauvegarde:world/level.dat", "sauvegarde:world/dimensions/minecraft/the_nether/region/r.0.0.mca", "actuel:server.properties", "actuel:plugins/Geyser-Spigot.jar" }));

        string[] ancien = { "world/level.dat", "world/region/r.0.0.mca", "world_nether/DIM-1/region/r.0.0.mca", "world_the_end/DIM1/region/r.0.0.mca", "server.properties" };
        Cas("serveur d'avant la 26.1, sauvegarde complète : les trois dossiers viennent de la sauvegarde",
            pareil(retour(ancien, new[] { "world/level.dat", "world_nether/DIM-1/region/r.-1.0.mca", "world_the_end/DIM1/region/r.0.0.mca", "ops.json" }),
                new[] { "sauvegarde:world/level.dat", "sauvegarde:world_nether/DIM-1/region/r.-1.0.mca", "sauvegarde:world_the_end/DIM1/region/r.0.0.mca", "actuel:server.properties" }));
        Cas("serveur d'avant la 26.1, sauvegarde faite avant ce correctif (world/ seul) : le Nether et l'End actuels restent",
            pareil(retour(ancien, new[] { "world/level.dat", "server.properties" }),
                new[] { "sauvegarde:world/level.dat", "actuel:world_nether/DIM-1/region/r.0.0.mca", "actuel:world_the_end/DIM1/region/r.0.0.mca", "actuel:server.properties" }));

        Cas("un fichier hors du monde n'est jamais remis", !remis("plugins/x.jar", new[] { "world/level.dat", "plugins/x.jar" }));
        Cas("« worldedit/ » n'est pas « world/ »", !remis("worldedit/config.yml", new[] { "world/level.dat" }));
        Cas("« world_nether_copie/ » n'est pas « world_nether/ »", !remis("world_nether_copie/level.dat", new[] { "world_nether/level.dat" }));
        Cas("la casse des chemins ne compte pas", remis("World/level.dat", new[] { "world/LEVEL.DAT" }));

        // Un plugin choisi sur le site crée la liste : une sauvegarde d'avant n'en a pas, à la même version du jeu.
        var fichier = type.Assembly.GetType("SurvieGifi.Fichier");
        Func<string[], object> manifeste = noms =>
        {
            var d = (System.Collections.IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string), fichier));
            foreach (var n in noms) d[n] = null;
            return d;
        };
        Func<string, Func<string, byte[]>> liste = json => f => f == "cloudex-mods.json" && json != null ? Encoding.UTF8.GetBytes(json) : null;
        Func<string, string, bool> logiciel = (ici, avant) => (bool)type.GetMethod("LogicielRevient").Invoke(null, new object[] {
            manifeste(new[] { "cloudex-mods.json", "server.jar", "plugins/x.jar" }), liste(ici),
            manifeste(avant == null ? new[] { "server.jar" } : new[] { "server.jar", "cloudex-mods.json" }), liste(avant) });
        Cas("sauvegarde d'avant le premier plugin choisi : les plugins d'aujourd'hui restent", !logiciel("{\"logiciel\":\"paper\",\"minecraft\":\"26.3\"}", null));
        Cas("sauvegarde d'une autre version du jeu : son logiciel revient",
            logiciel("{\"logiciel\":\"paper\",\"minecraft\":\"26.3\"}", "{\"logiciel\":\"paper\",\"minecraft\":\"26.2\"}"));

        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }
}
