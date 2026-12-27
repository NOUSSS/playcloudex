// Essai de Box (Box.cs) contre la fausse box d'essai-box.mjs : ordre des méthodes, port exact, refus, et
// Fermer laisse la box comme avant. Chaque délai d'une box muette dure de 2 à 10 s : les cas sont rangés en
// groupes, à lancer ensemble, chacun avec sa fausse box.
// Usage : node essai-box.mjs 19000 15351 18790 & mono essai-box.exe <Cloudex.exe> 19000 15351 18790 <groupe, de 1 à 7>
using System;
using System.Net;
using System.Reflection;
using System.Text;

class EssaiBox : EssaiCommun
{
    static string http;
    static Type box;

    static string Requete(string chemin, string corps)
    {
        var c = new WebClient { Proxy = null };
        c.Headers["content-type"] = "application/json";
        return corps == null ? c.DownloadString(http + chemin) : c.UploadString(http + chemin, corps);
    }

    static void Regler(string json) { Requete("/reglage", json); }
    static string Etat() { return Requete("/etat", null); }

    // Rend l'ouverture, ou le message de l'exception.
    static object Ouvrir(string proto, int externe)
    {
        try
        {
            return box.GetMethod("Ouvrir").Invoke(null, new object[] { proto, externe, 25565, "127.0.0.1", "127.0.0.1", null });
        }
        catch (TargetInvocationException ex) { return ex.InnerException.GetType().Name + ":" + ex.InnerException.Message; }
    }

    static string Champ(object o, string nom) { var f = o.GetType().GetField(nom); return f == null ? null : Convert.ToString(f.GetValue(o)); }
    static void Fermer(object o) { box.GetMethod("Fermer").Invoke(null, new[] { o }); }

    static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        box = Assembly.LoadFrom(args[0]).GetType("Cloudex.Box");
        box.GetField("PortSsdp").SetValue(null, int.Parse(args[1]));
        box.GetField("PortPmp").SetValue(null, int.Parse(args[2]));
        http = "http://127.0.0.1:" + args[3];
        switch (args[4])
        {
            case "1": Upnp(); Lente(); break;
            case "2": Pcp(); break;
            case "3": SansPort(); break;
            default: Essayer(args[4], int.Parse(args[3]) + 1); break;
        }
        Console.WriteLine(ok + " réussis, " + ko + " échec(s)");
        return ko == 0 && ok > 0 ? 0 : 1;
    }

    static void Upnp()
    {
        Regler("{}");
        object o = Ouvrir("TCP", 25602);
        Cas("UPnP : ouvert par UPnP, IP de la box rendue", Champ(o, "Methode") == "upnp" && Champ(o, "IpExterne") == "82.66.1.2", o.ToString());
        string e = Etat();
        Cas("UPnP : TCP 25602 → 127.0.0.1:25565, au nom de Cloudex, pour 2 h (la box referme si l'appli meurt)", e.Contains("\"TCP 25602\":{\"client\":\"127.0.0.1\",\"interne\":25565,\"desc\":\"Cloudex (connexion directe)\",\"duree\":7200"), e);
        Fermer(o);
        Cas("UPnP : Fermer retire la redirection", !Etat().Contains("TCP 25602"), Etat());

        Regler("{\"permanentSeulement\":true}");
        o = Ouvrir("UDP", 25603);
        e = Etat();
        Cas("UPnP : box qui n'accepte que les ports sans fin → sans fin, en UDP", Champ(o, "Methode") == "upnp" && e.Contains("\"UDP 25603\"") && e.Contains("\"duree\":0"), e);

        Regler("{\"deja\":{\"TCP 25602\":{\"client\":\"127.0.0.1\",\"interne\":25565,\"desc\":\"Minecraft\",\"duree\":0,\"methode\":\"upnp\"}}}");
        o = Ouvrir("TCP", 25602);
        Fermer(o);
        e = Etat();
        Cas("Redirection faite à la main vers ce PC : utilisée, ni remplacée ni effacée", Champ(o, "Methode") == "main" && e.Contains("\"desc\":\"Minecraft\"") && !e.Contains("AddPortMapping"), o + " " + e);

        Regler("{\"deja\":{\"TCP 25602\":{\"client\":\"192.168.1.50\",\"interne\":25565,\"desc\":\"autre\",\"duree\":0,\"methode\":\"upnp\"}}}");
        o = Ouvrir("TCP", 25602);
        e = Etat();
        Cas("UPnP : port déjà ouvert vers un autre appareil → port-pris, rien touché", o.ToString() == "InvalidOperationException:port-pris" && e.Contains("192.168.1.50") && !e.Contains("pcp"), o + " " + e);

        Regler("{\"deja\":{\"TCP 25602\":{\"client\":\"127.0.0.1\",\"interne\":25565,\"desc\":\"Cloudex (connexion directe)\",\"duree\":0,\"methode\":\"upnp\"}}}");
        o = Ouvrir("TCP", 25602);
        Cas("UPnP : redirection déjà là vers ce PC (lancement précédent) → reprise", Champ(o, "Methode") == "upnp", o.ToString());

        Regler("{\"profonde\":true}");
        o = Ouvrir("TCP", 25602);
        Cas("UPnP : description sans fin de niveaux → laissée de côté, PCP", Champ(o, "Methode") == "pcp", o.ToString());
    }

    static void Pcp()
    {
        Regler("{\"upnp\":false}");
        object o = Ouvrir("TCP", 25602);
        string e = Etat();
        Cas("Sans UPnP : PCP", Champ(o, "Methode") == "pcp" && Champ(o, "IpExterne") == "82.66.1.2" && e.Contains("\"TCP 25602\""), o + " " + e);
        object o2 = box.GetMethod("Renouveler").Invoke(null, new[] { o });
        e = Etat();
        int premier = e.IndexOf("pcp TCP 25602 7200 "), second = e.LastIndexOf("pcp TCP 25602 7200 ");
        Cas("PCP : Renouveler redemande avec le même nonce", Champ(o2, "Methode") == "pcp" && premier >= 0 && second > premier
            && e.Substring(premier, 43) == e.Substring(second, 43), e);
        Fermer(o);
        e = Etat();
        Cas("PCP : Fermer envoie une durée 0 et la redirection part", e.Contains("pcp TCP 25602 0 ") && !e.Contains("\"TCP 25602\""), e);

        Regler("{\"autreAppareil\":true}");
        o = Ouvrir("TCP", 25602);
        e = Etat();
        Cas("UPnP d'un appareil qui n'est pas la box : laissé de côté, PCP de la box", Champ(o, "Methode") == "pcp" && !e.Contains("soap"), o + " " + e);

        Regler("{\"upnp\":false,\"pcpAutrePort\":true}");
        o = Ouvrir("TCP", 25602);
        e = Etat();
        Cas("PCP : la box donne un autre port → port-pris et rien ne reste", o.ToString() == "InvalidOperationException:port-pris" && e.Contains("\"redirections\":{}"), o + " " + e);

        Regler("{\"upnp\":false,\"pcp\":false}");
        o = Ouvrir("UDP", 25604);
        e = Etat();
        Cas("Box NAT-PMP seulement : NAT-PMP, en UDP", Champ(o, "Methode") == "nat-pmp" && e.Contains("\"UDP 25604\"") && e.Contains("pmp UDP 25565 25604 7200"), o + " " + e);
        Fermer(o);
        Cas("NAT-PMP : Fermer retire la redirection", !Etat().Contains("\"UDP 25604\""), Etat());

    }

    static void SansPort()
    {
        Regler("{\"upnp\":false,\"pcp\":false,\"pmp\":false}");
        object o = Ouvrir("TCP", 25602);
        Cas("Aucune méthode : raison upnp", o.ToString() == "InvalidOperationException:upnp", o.ToString());

        var autre = box.Assembly.GetType("Cloudex.Protections").GetMethod("Autre");
        Func<string, long, bool> actif = (nom, etat) => (bool)autre.Invoke(null, new object[] { nom, etat });
        Cas("Antivirus d'un autre éditeur : seulement s'il est actif, et pas celui de Windows",
            actif("Avast Antivirus", 0x41000) && actif("Bitdefender Antivirus", 0x41000) && !actif("Avast Antivirus", 0x40000) && !actif("Avast Antivirus", 0x43000)
            && !actif("Windows Defender", 0x61100) && !actif("Antivirus Microsoft Defender", 0x61100) && !actif(null, 0x41000), "");

        Regler("{\"ip\":\"100.70.1.2\"}");
        o = Ouvrir("TCP", 25602);
        string e = Etat();
        Cas("IP de la box partagée (100.64/10) : raison ip, port refermé", o.ToString() == "InvalidOperationException:ip" && e.Contains("\"redirections\":{}"), o + " " + e);

        Regler("{\"upnp\":false,\"ip\":\"192.168.0.10\"}");
        o = Ouvrir("TCP", 25602);
        e = Etat();
        Cas("Box derrière une autre box (PCP) : raison ip, port refermé", o.ToString() == "InvalidOperationException:ip" && e.Contains("\"redirections\":{}"), o + " " + e);

    }

    // Plus lente que la recherche de Box : seule celle de ConnexionDirecte l'entend.
    static void Lente()
    {
        Regler("{\"lente\":3500,\"pcp\":false,\"pmp\":false}");
        object o;
        try { o = box.Assembly.GetType("Cloudex.ConnexionDirecte").GetMethod("Ouvrir").Invoke(null, new object[] { "TCP", 25602, 25565, "127.0.0.1", null, "127.0.0.1" }); }
        catch (TargetInvocationException ex) { o = ex.InnerException; }
        string e = Etat();
        Cas("Box lente à répondre à la recherche : ouverte quand même, une seule fois", Champ(o, "Methode") == "upnp" && e.Split(new[] { "AddPortMapping" }, StringSplitOptions.None).Length == 2, o + " " + e);
    }

    // L'appli écoute au port du serveur et le Worker (joué par essai-box.mjs) s'y connecte. « Faire » attend 10 s la
    // vraie box de ce PC.
    static void Essayer(string groupe, int libre)
    {
        var essai = box.Assembly.GetType("Cloudex.EssaiBox");
        box.Assembly.GetType("Cloudex.Connexion").GetField("Url").SetValue(null, http);
        var journal = new System.Collections.Generic.List<string>();
        var occupe = new System.Net.Sockets.TcpListener(IPAddress.Any, libre);
        Func<object> faire = () =>
        {
            object rendu = essai.GetMethod("Faire").Invoke(null, new object[] { "CODE", libre, libre, false, new Action<string>(journal.Add) });
            if (groupe != "7") { occupe.Start(); occupe.Stop(); }   // refusé si Faire n'a pas rendu le port
            return rendu;
        };
        Func<object, string> conclure = c => (string)essai.GetMethod("Conclure").Invoke(null, new[] { c });
        if (groupe == "4")
        {
            Regler("{}");
            object constat = faire();
            Cas("Essai de la box : le Worker entre, mais avec une adresse locale : pas ouvert", Champ(constat, "Joint4") == "True" && conclure(constat) == "adresse-locale");
            constat.GetType().GetField("Locale").SetValue(constat, false);
            Cas("Essai de la box : le Worker lit le mot de l'appli, on peut héberger", conclure(constat) == null && Champ(constat, "Fai") == "orange", string.Join(" | ", journal.ToArray()));
        }
        if (groupe == "5")
        {
            Regler("{\"muettes\":6}");
            Cas("Essai de la box : des connexions muettes n'empêchent pas le Worker de lire le mot", Champ(faire(), "Joint4") == "True", string.Join(" | ", journal.ToArray()));
        }
        if (groupe == "6")
        {
            Regler("{\"boxFermee\":true}");
            object constat = faire();
            Cas("Essai de la box : fermée, et le port est rendu à chaque fois", Champ(constat, "Joint4") == "False" && conclure(constat) == "upnp", conclure(constat) + " " + string.Join(" | ", journal.ToArray()));
        }
        if (groupe == "7")
        {
            occupe.Start();
            Cas("Essai de la box : port déjà pris sur ce PC, on n'empêche pas d'héberger", conclure(faire()) == null);
            occupe.Stop();
        }
        if (groupe != "4") return;

        // Cas montré à l'hôte selon ce que disent la box et le Worker.
        Func<string, string, string, bool, bool, string> cas = (raisonBox, ipBox, fai, joint6, vpn) =>
        {
            object c = Activator.CreateInstance(essai.GetNestedType("Constat"));
            Action<string, object> mettre = (n, v) => c.GetType().GetField(n).SetValue(c, v);
            mettre("RaisonBox", raisonBox); mettre("IpBox", ipBox); mettre("IpVue", "82.66.1.2"); mettre("Fai", fai); mettre("Joint6", joint6); mettre("Vpn", vpn);
            return conclure(c);
        };
        Cas("Box muette → upnp", cas("upnp", null, "free", false, false) == "upnp");
        Cas("Box ouverte mais l'adresse d'Internet n'est pas la sienne → ip", cas(null, "82.66.9.9", "orange", false, false) == "ip");
        Cas("Freebox ouverte, rien n'arrive (IPv4 partagée, un quart des ports) → ip", cas(null, "82.66.1.2", "free", false, false) == "ip");
        Cas("Box ouverte, rien n'arrive → ferme", cas(null, "82.66.1.2", "sfr", false, false) == "ferme");
        Cas("Port vers un autre appareil → port", cas("port-pris", null, "sfr", false, false) == "port");
        Cas("4G → mobile", cas("upnp", null, "free-mobile", false, false) == "mobile");
        Cas("IPv6 seulement → ipv6", cas("ip", null, "free", true, false) == "ipv6");
        Cas("VPN → vpn ; VPN qui ne touche pas la connexion → la vraie cause", cas("upnp", null, "free", false, true) == "vpn" && cas(null, "82.66.1.2", "sfr", false, true) == "ferme");
    }
}
