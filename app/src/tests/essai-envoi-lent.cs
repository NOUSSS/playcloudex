// Essai : que valent Timeout et ReadWriteTimeout de HttpWebRequest quand le corps d'un PUT part
// lentement ? Un faux serveur local lit 16 Mo à 1 Mo/s (16 s au moins) ; le client envoie comme
// Nuage.EnvoyerObjet, avec des délais de 4 s, en HTTP puis en HTTPS (le cloud est en HTTPS :
// c'est ce résultat qui compte). Aucun réseau extérieur, aucun fichier, environ 3 minutes.
// Sous Windows (c'est le .NET Framework de l'appli qui compte), dans PowerShell :
//   & C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /codepage:65001 "/out:$env:TEMP\essai-envoi-lent.exe" app\src\tests\essai-envoi-lent.cs
//   & "$env:TEMP\essai-envoi-lent.exe"
// (Si le certificat de l'essai ne peut pas être fait sur place, donner en argument un fichier PFX
// de mot de passe « essai ».)
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

static class EssaiEnvoiLent
{
    const int Taille = 16 * 1024 * 1024;
    const int Bloc = 64 * 1024;
    const int DelaiCourt = 4000;

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        ServicePointManager.Expect100Continue = false;   // comme l'appli (Program.Main)
        ServicePointManager.UseNagleAlgorithm = false;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.ServerCertificateValidationCallback = (o, c, chaine, erreurs) => true;   // certificat de l'essai, fait ici

        Console.WriteLine(".NET : " + Environment.Version + ", " + Environment.OSVersion);
        Console.WriteLine("Corps de " + (Taille >> 20) + " Mo lu à 1 Mo/s par le faux serveur : un envoi complet dure au moins " + (Taille >> 20) + " s.");
        bool[] http = Serie("HTTP", null);
        bool[] https = null;
        try { https = Serie("HTTPS", args.Length > 0 ? new X509Certificate2(args[0], "essai") : Certificat()); }
        catch (Exception ex) { Console.WriteLine("HTTPS : essai impossible ici (" + ex.GetType().Name + " : " + ex.Message + ")"); }

        bool[] r = https ?? http;
        string verdict;
        if (r[0]) verdict = "B : une seule écriture lente n'est pas coupée par le délai. Le constat est faux : arrêter le plan.";
        else if (r[1]) verdict = "A : le délai coupe une écriture unique trop longue, pas une suite de blocs.";
        else if (r[2]) verdict = "C : Timeout borne tout l'envoi du corps, par blocs ou non.";
        else verdict = "? : même le témoin échoue. Arrêter et rendre compte avec cette sortie.";
        Console.WriteLine();
        Console.WriteLine("VERDICT (" + (https != null ? "HTTPS" : "HTTP seulement, à confirmer") + ") " + verdict);
        return 0;
    }

    static bool[] Serie(string nom, X509Certificate2 certificat)
    {
        var ecoute = new TcpListener(IPAddress.Loopback, 0);
        ecoute.Server.ReceiveBufferSize = Bloc;   // petit tampon : le client sent vite la lenteur
        ecoute.Start();
        int port = ((IPEndPoint)ecoute.LocalEndpoint).Port;
        new Thread(() => Servir(ecoute, certificat)) { IsBackground = true }.Start();
        string url = (certificat != null ? "https" : "http") + "://127.0.0.1:" + port + "/objet/essai";
        Console.WriteLine();
        return new[]
        {
            Essai(nom + " 1. une seule écriture, Timeout et ReadWriteTimeout de 4 s", url, false, DelaiCourt, DelaiCourt),
            Essai(nom + " 2. écriture par blocs de 64 Ko, Timeout et ReadWriteTimeout de 4 s", url, true, DelaiCourt, DelaiCourt),
            Essai(nom + " 3. écriture par blocs, Timeout de 120 s, ReadWriteTimeout de 4 s", url, true, 120000, DelaiCourt)
        };
    }

    // Certificat de l'essai, fait en mémoire (repris par son PFX : Windows veut une clé qu'il peut relire).
    static X509Certificate2 Certificat()
    {
        using (var rsa = RSA.Create(2048))
        {
            var demande = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using (var c = demande.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(2)))
                return new X509Certificate2(c.Export(X509ContentType.Pfx, "essai"), "essai");
        }
    }

    // Envoie comme Nuage.EnvoyerObjet. Vrai si le serveur a tout reçu et répondu.
    static bool Essai(string nom, string url, bool parBlocs, int timeout, int lectureEcriture)
    {
        var corps = new byte[Taille];
        var chrono = Stopwatch.StartNew();
        string etape = "GetRequestStream";
        try
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "PUT";
            req.Proxy = null;
            req.KeepAlive = false;
            req.Timeout = timeout;
            req.ReadWriteTimeout = lectureEcriture;
            req.ContentType = "application/gzip";
            req.ContentLength = corps.Length;
            req.AllowWriteStreamBuffering = false;
            using (var flux = req.GetRequestStream())
            {
                etape = "Write";
                if (!parBlocs) flux.Write(corps, 0, corps.Length);
                else
                    for (int fait = 0; fait < corps.Length; fait += Bloc)
                        flux.Write(corps, fait, Math.Min(Bloc, corps.Length - fait));
            }
            etape = "GetResponse";
            using (req.GetResponse()) { }
            Console.WriteLine(nom + " -> REUSSI en " + (chrono.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(nom + " -> ECHEC après " + (chrono.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s, pendant " + etape
                + " : " + ex.GetType().Name + " (" + ex.Message + ")");
            return false;
        }
    }

    // Faux serveur : pour chaque connexion (une tâche chacune), lit l'en-tête, puis le corps par
    // blocs de 64 Ko toutes les 62 ms (1 Mo/s au plus), et répond 200.
    static void Servir(TcpListener ecoute, X509Certificate2 certificat)
    {
        while (true)
        {
            TcpClient client;
            try { client = ecoute.AcceptTcpClient(); }
            catch { return; }
            new Thread(() =>
            {
                try { using (client) Repondre(client, certificat); }
                catch { }
            }) { IsBackground = true }.Start();
        }
    }

    static void Repondre(TcpClient client, X509Certificate2 certificat)
    {
        Stream flux = client.GetStream();
        if (certificat != null)
        {
            var tls = new SslStream(flux, false);
            tls.AuthenticateAsServer(certificat, false, SslProtocols.Tls12, false);
            flux = tls;
        }
        var tampon = new byte[Bloc];
        var entete = new StringBuilder();
        int fin = -1;
        while (fin < 0)
        {
            int n = flux.Read(tampon, 0, 1024);
            if (n <= 0) return;
            entete.Append(Encoding.ASCII.GetString(tampon, 0, n));
            fin = entete.ToString().IndexOf("\r\n\r\n", StringComparison.Ordinal);
        }
        string texte = entete.ToString();
        long recu = texte.Length - (fin + 4), attendu = 0;
        foreach (var ligne in texte.Substring(0, fin).Split('\n'))
            if (ligne.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                attendu = long.Parse(ligne.Substring(15).Trim());
        while (recu < attendu)
        {
            Thread.Sleep(62);
            int n = flux.Read(tampon, 0, tampon.Length);
            if (n <= 0) return;
            recu += n;
        }
        byte[] reponse = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
        flux.Write(reponse, 0, reponse.Length);
        flux.Flush();
    }
}
