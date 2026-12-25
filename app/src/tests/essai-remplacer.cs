// Essai de Nuage.Remplacer et de Creation.PlacerPuisEnregistrer : ce qui reste sur le disque quand une mise à
// jour ou une création s'arrête au mauvais moment. En C# 5, pour se compiler aussi avec le csc de Windows.
// Linux : mcs -codepage:utf8 -out:/tmp/build/essai-remplacer.exe essai-remplacer.cs && mono /tmp/build/essai-remplacer.exe <Cloudex.exe>
// Windows : C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 /out:essai-remplacer.exe essai-remplacer.cs
//           puis essai-remplacer.exe <copie de test de Cloudex.exe> (un cas de plus : un vrai exe qui tourne).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;

static class EssaiRemplacer
{
    static int ok, ko;
    static string racine;
    static int numero;

    static void Cas(string nom, bool bon)
    {
        Console.WriteLine((bon ? "OK    " : "ECHEC ") + nom);
        if (bon) ok++; else ko++;
    }

    // Un dossier neuf par cas.
    static string Neuf()
    {
        string d = Path.Combine(racine, "cas" + (++numero));
        Directory.CreateDirectory(d);
        return d;
    }

    static string Lu(string fichier)
    {
        return File.Exists(fichier) ? File.ReadAllText(fichier) : null;
    }

    // L'erreur levée par un appel fait par réflexion, ou null.
    static Exception Erreur(Action appel)
    {
        try { appel(); return null; }
        catch (TargetInvocationException ex) { return ex.InnerException; }
    }

    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--dormir") { Thread.Sleep(30000); return 0; }
        Console.OutputEncoding = new UTF8Encoding(false);
        var appli = Assembly.LoadFrom(args[0]);
        var nuage = appli.GetType("Cloudex.Nuage");
        var creation = appli.GetType("Cloudex.Creation");
        var remplacer4 = nuage == null ? null : nuage.GetMethod("Remplacer", new[] { typeof(string), typeof(string), typeof(Action<string>), typeof(Action<string, string>) });
        var remplacer2 = nuage == null ? null : nuage.GetMethod("Remplacer", new[] { typeof(string), typeof(string) });
        var placer = creation == null ? null : creation.GetMethod("PlacerPuisEnregistrer", new[] { typeof(string), typeof(string), typeof(Action) });
        if (remplacer4 == null || remplacer2 == null || placer == null)
        {
            Console.WriteLine("ECHEC Nuage.Remplacer(source, destination, supprimer, deplacer) ou Creation.PlacerPuisEnregistrer n'existe pas");
            return 1;
        }
        racine = Path.Combine(Path.GetTempPath(), "essai-remplacer-" + Process.GetCurrentProcess().Id);
        if (Directory.Exists(racine)) Directory.Delete(racine, true);
        Directory.CreateDirectory(racine);
        try
        {
            Remplacer(remplacer4, remplacer2);
            Placer(placer);
            Precieux(appli);
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) ExeQuiTourne(remplacer2);
            else Console.WriteLine("      (cas « un vrai exe qui tourne » : sous Windows seulement)");
        }
        finally
        {
            try { Directory.Delete(racine, true); }
            catch { }
        }
        Console.WriteLine();
        Console.WriteLine(ok + " réussis, " + ko + " en échec");
        return ko == 0 ? 0 : 1;
    }

    static void Remplacer(MethodInfo remplacer4, MethodInfo remplacer2)
    {
        Action<string> supprimer = File.Delete;
        Action<string, string> deplacer = File.Move;
        // Windows refuse de supprimer un exe ou une DLL qui tourne, mais accepte de les renommer.
        Action<string> utilise = f => { throw new IOException("fichier utilisé (joué par l'essai)"); };

        string d = Neuf(), source = Path.Combine(d, "x.telechargement"), destination = Path.Combine(d, "x.exe");
        File.WriteAllText(source, "nouveau");
        remplacer2.Invoke(null, new object[] { source, destination });
        Cas("pas d'ancien fichier : le nouveau est en place", Lu(destination) == "nouveau" && !File.Exists(source));

        d = Neuf(); source = Path.Combine(d, "x.telechargement"); destination = Path.Combine(d, "x.exe");
        File.WriteAllText(source, "nouveau"); File.WriteAllText(destination, "ancien");
        remplacer2.Invoke(null, new object[] { source, destination });
        Cas("ancien fichier libre : remplacé, sans « .ancien »", Lu(destination) == "nouveau" && Directory.GetFiles(d).Length == 1);

        d = Neuf(); source = Path.Combine(d, "x.telechargement"); destination = Path.Combine(d, "x.exe");
        File.WriteAllText(source, "nouveau"); File.WriteAllText(destination, "ancien");
        remplacer4.Invoke(null, new object[] { source, destination, utilise, deplacer });
        var anciens = Directory.GetFiles(d, "*.ancien");
        Cas("ancien fichier utilisé : le nouveau est en place, l'ancien est en « .ancien »",
            Lu(destination) == "nouveau" && anciens.Length == 1 && Lu(anciens[0]) == "ancien");

        // Le cas du plan : l'ancien est parti en « .ancien », puis le nouveau ne prend pas sa place.
        d = Neuf(); source = Path.Combine(d, "x.telechargement"); destination = Path.Combine(d, "x.exe");
        File.WriteAllText(source, "nouveau"); File.WriteAllText(destination, "ancien");
        string s = source;
        Action<string, string> nouveauRefuse = (de, vers) =>
        {
            if (de == s) throw new IOException("nouveau fichier tenu (joué par l'essai)");
            File.Move(de, vers);
        };
        var erreur = Erreur(() => remplacer4.Invoke(null, new object[] { source, destination, utilise, nouveauRefuse }));
        Cas("ancien utilisé, nouveau refusé : l'erreur remonte", erreur is IOException && erreur.Message.Contains("nouveau fichier tenu"));
        Cas("ancien utilisé, nouveau refusé : l'ancien fichier est de retour à sa place", Lu(destination) == "ancien");
        Cas("ancien utilisé, nouveau refusé : plus de « .ancien », le téléchargement est toujours là",
            Directory.GetFiles(d, "*.ancien").Length == 0 && Lu(source) == "nouveau");

        // Même le retour de l'ancien est refusé : l'erreur d'origine remonte quand même, rien n'est effacé.
        d = Neuf(); source = Path.Combine(d, "x.telechargement"); destination = Path.Combine(d, "x.exe");
        File.WriteAllText(source, "nouveau"); File.WriteAllText(destination, "ancien");
        int appels = 0;
        Action<string, string> toutRefuse = (de, vers) =>
        {
            if (++appels == 1) { File.Move(de, vers); return; }
            throw new IOException("refus numéro " + appels + " (joué par l'essai)");
        };
        erreur = Erreur(() => remplacer4.Invoke(null, new object[] { source, destination, utilise, toutRefuse }));
        anciens = Directory.GetFiles(d, "*.ancien");
        Cas("retour de l'ancien refusé aussi : c'est la première erreur qui remonte, l'ancien reste en « .ancien »",
            erreur is IOException && erreur.Message.Contains("refus numéro 2") && anciens.Length == 1 && Lu(anciens[0]) == "ancien" && Lu(source) == "nouveau");

        d = Neuf(); source = Path.Combine(d, "absent.telechargement"); destination = Path.Combine(d, "x.exe");
        File.WriteAllText(destination, "ancien");
        erreur = Erreur(() => remplacer4.Invoke(null, new object[] { source, destination, supprimer, deplacer }));
        Cas("ancien fichier libre, nouveau introuvable : l'erreur remonte (comme avant)", erreur != null);
    }

    static void Placer(MethodInfo placer)
    {
        string d = Neuf(), temp = Path.Combine(d, "monde.creation"), dossier = Path.Combine(d, "monde");
        Directory.CreateDirectory(temp); File.WriteAllText(Path.Combine(temp, "paper.jar"), "jar");
        bool enPlaceAvant = false; int enregistrements = 0;
        string t1 = temp, d1 = dossier;
        Action enregistrer = () => { enregistrements++; enPlaceAvant = File.Exists(Path.Combine(d1, "paper.jar")) && !Directory.Exists(t1); };
        placer.Invoke(null, new object[] { temp, dossier, enregistrer });
        Cas("création : le dossier est à sa place avant l'enregistrement", enPlaceAvant && enregistrements == 1);
        Cas("création : à la fin, le dossier est en place et le dossier de préparation n'existe plus",
            Lu(Path.Combine(dossier, "paper.jar")) == "jar" && !Directory.Exists(temp));

        d = Neuf(); temp = Path.Combine(d, "monde.creation"); dossier = Path.Combine(d, "monde");
        Directory.CreateDirectory(temp); File.WriteAllText(Path.Combine(temp, "paper.jar"), "jar");
        Directory.CreateDirectory(dossier);
        placer.Invoke(null, new object[] { temp, dossier, (Action)(() => { }) });
        Cas("création : un dossier vide déjà là est remplacé", Lu(Path.Combine(dossier, "paper.jar")) == "jar" && !Directory.Exists(temp));

        d = Neuf(); temp = Path.Combine(d, "monde.creation"); dossier = Path.Combine(d, "monde");
        Directory.CreateDirectory(temp); File.WriteAllText(Path.Combine(temp, "paper.jar"), "jar");
        var erreur = Erreur(() => placer.Invoke(null, new object[] { temp, dossier, (Action)(() => { throw new Exception("le cloud refuse (joué par l'essai)"); }) }));
        Cas("enregistrement refusé : l'erreur remonte", erreur != null && erreur.Message.Contains("le cloud refuse"));
        Cas("enregistrement refusé : le dossier est retourné de côté, la place est libre pour un nouvel essai",
            !Directory.Exists(dossier) && Lu(Path.Combine(temp, "paper.jar")) == "jar");

        // Le dossier ne peut pas prendre sa place (ici : la place est occupée) : environ 2 secondes d'essais.
        d = Neuf(); temp = Path.Combine(d, "monde.creation"); dossier = Path.Combine(d, "monde");
        Directory.CreateDirectory(temp); File.WriteAllText(Path.Combine(temp, "paper.jar"), "jar");
        Directory.CreateDirectory(dossier); File.WriteAllText(Path.Combine(dossier, "autre.txt"), "autre");
        enregistrements = 0;
        erreur = Erreur(() => placer.Invoke(null, new object[] { temp, dossier, (Action)(() => { enregistrements++; }) }));
        Cas("dossier impossible à mettre en place : l'erreur le dit, et que rien n'a été enregistré",
            erreur != null && erreur.Message.Contains("n'a pas pu être mis en place") && erreur.Message.Contains("rien n'a été enregistré"));
        Cas("dossier impossible à mettre en place : aucun enregistrement n'a été tenté", enregistrements == 0);
        Cas("dossier impossible à mettre en place : rien n'a bougé sur le disque",
            Lu(Path.Combine(temp, "paper.jar")) == "jar" && Lu(Path.Combine(dossier, "autre.txt")) == "autre");
    }

    // moi.json et serveurs.json tenus ou abîmés au lancement : ce qu'ils contiennent n'est jamais perdu.
    static void Precieux(Assembly appli)
    {
        const BindingFlags tout = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        Type chemins = appli.GetType("Cloudex.Chemins"), type = appli.GetType("Cloudex.Moi"), serveurs = appli.GetType("Cloudex.MesServeurs");
        string f = (string)chemins.GetField("Moi", tout).GetValue(null), liste = (string)chemins.GetField("ListeServeurs", tout).GetValue(null);
        Directory.CreateDirectory(Path.GetDirectoryName(f));
        Func<object> charger = () => type.GetMethod("Charger", tout).Invoke(null, null);
        Func<object, bool> enregistrer = m => (bool)type.GetMethod("Enregistrer", tout).Invoke(m, null);
        Func<bool> perdue = () => { serveurs.GetMethod("Charger", tout).Invoke(null, null); return (bool)serveurs.GetField("Perdue", tout).GetValue(null); };
        Action ecrireListe = () => serveurs.GetMethod("Enregistrer", tout).Invoke(null, null);

        var moi = charger();
        type.GetProperty("Phrase", tout).SetValue(moi, "un deux trois quatre", null);
        enregistrer(moi);
        string bon = Lu(f);
        object lu;
        using (new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)) lu = charger();
        Cas("moi.json tenu au lancement : rien ne l'écrase, même ensuite", !enregistrer(lu) && Lu(f) == bon);
        using (var tenu = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            new Thread(() => { Thread.Sleep(300); tenu.Dispose(); }).Start();
            lu = charger();
        }
        Cas("moi.json tenu un instant : relu, et de nouveau écrit", (string)type.GetProperty("Phrase", tout).GetValue(lu, null) == "un deux trois quatre" && enregistrer(lu));
        File.WriteAllText(f, "\0\0\0\0");
        charger();
        Cas("moi.json abîmé : gardé à côté", Lu(f + ".abime") == "\0\0\0\0" && Lu(f).Contains("machine"));

        bool sans = perdue();
        ecrireListe();
        Cas("serveurs.json absent : perdu, et une liste vide ne s'écrit pas", sans && !File.Exists(liste));
        File.WriteAllText(liste, "{\"dernier\":null,\"serveurs\":[]}");
        Cas("serveurs.json vide : serveurs quittés, pas perdus", !perdue());
        const string deux = "{\"dernier\":null,\"serveurs\":[{\"id\":\"un\",\"code\":\"A\"},{\"id\":\"deux\",\"code\":\"B\"}]}";
        File.WriteAllText(liste, deux);
        using (new FileStream(liste, FileMode.Open, FileAccess.Read, FileShare.None)) perdue();
        // Relue par la liste des groupes : ce que MesServeurs a en mémoire reste vide.
        appli.GetType("Cloudex.Groupes").GetMethod("Tous", tout).Invoke(null, new[] { chemins.GetField("Racine", tout).GetValue(null) });
        var liste1 = (System.Collections.IList)serveurs.GetField("Liste", tout).GetValue(null);
        liste1.Add(Activator.CreateInstance(appli.GetType("Cloudex.InfosServeur"), true));
        ecrireListe();
        Cas("serveurs.json tenu au lancement puis relu par les groupes : toujours pas écrasé", Lu(liste) == deux);
        File.Delete(liste);
        liste1.Clear();
    }

    // Windows seulement, avec le vrai Remplacer : la destination est un exe qui tourne (suppression
    // refusée, renommage accepté) et le nouveau fichier est tenu ouvert (déplacement refusé).
    static void ExeQuiTourne(MethodInfo remplacer2)
    {
        string d = Neuf(), source = Path.Combine(d, "x.telechargement"), destination = Path.Combine(d, "occupe.exe");
        File.Copy(Assembly.GetExecutingAssembly().Location, destination);
        long taille = new FileInfo(destination).Length;
        File.WriteAllText(source, "nouveau");
        var p = Process.Start(new ProcessStartInfo(destination, "--dormir") { UseShellExecute = false, CreateNoWindow = true });
        try
        {
            Thread.Sleep(1000);
            Exception erreur;
            using (new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None))
                erreur = Erreur(() => remplacer2.Invoke(null, new object[] { source, destination }));
            Cas("un vrai exe qui tourne, nouveau fichier tenu ouvert : l'erreur remonte", erreur != null);
            Cas("un vrai exe qui tourne, nouveau fichier tenu ouvert : l'exe est toujours à sa place",
                File.Exists(destination) && new FileInfo(destination).Length == taille);
            Cas("un vrai exe qui tourne, nouveau fichier tenu ouvert : plus de « .ancien »", Directory.GetFiles(d, "*.ancien").Length == 0);
        }
        finally
        {
            try { p.Kill(); p.WaitForExit(5000); }
            catch { }
        }
    }
}
