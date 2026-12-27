// La vraie fenêtre de Cloudex (mono ou Windows), contre le vrai Worker local : nouveau build de Paper. banc <Cloudex.exe> <dossier du serveur> <port> <cas>
using System; using System.Collections; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Net; using System.Reflection; using System.Threading.Tasks; using System.Windows.Forms;
static class Banc {
  const BindingFlags T = BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
  static object f; static Type tf; static int ko; static string dossier, url, cas; static Assembly asm;
  static object G(string n){ var c=tf.GetField(n,T); return c!=null?c.GetValue(f):tf.GetProperty(n,T).GetValue(f,null);} static void S(string n,object v){ tf.GetField(n,T).SetValue(f,v);}
  static object A(string n,params object[] a){ var m0=tf.GetMethods(T).First(m=>m.Name==n&&m.GetParameters().Length>=a.Length&&m.GetParameters().Skip(a.Length).All(p=>p.IsOptional)); return m0.Invoke(f,a.Concat(m0.GetParameters().Skip(a.Length).Select(p=>p.DefaultValue)).ToArray());}
  static Type Y(string n){ return asm.GetType("Cloudex."+n,true); }
  static string Etat(){ return G("etat").ToString(); }
  static string E(string n){ return Environment.GetEnvironmentVariable(n); }
  static async Task<bool> Att(string quoi,Func<bool> c,int s=20){ var t=Stopwatch.StartNew(); while(t.Elapsed.TotalSeconds<s){ if(c()) return true; await Task.Delay(20);} Console.WriteLine("DELAI "+quoi+" etat="+Etat()+" detail="+G("detail")); return false; }
  static void Cas(string n,bool b){ Console.WriteLine((b?"OK    ":"ECHEC ")+n); if(!b) ko++; }
  static bool Ligne(){ return Etat()=="EnLigne"; } static bool Arretee(){ return Etat()=="Arrete"&&G("jeton")==null; }
  static List<string> Dit(){ var l=((IEnumerable<string>)G("historique")).ToList(); string j="app/journal-appli.txt"; if(File.Exists(j)) l.AddRange(File.ReadAllLines(j)); return l; }
  static void Montrer(string filtre){ foreach(var l in Dit().Where(x=>System.Text.RegularExpressions.Regex.IsMatch(x,filtre)).Select(x=>System.Text.RegularExpressions.Regex.Replace(x,@"^[\d\-: ]+","")).Distinct()) Console.WriteLine("   | "+l); }
  static string Aot{ get{ return (string)G("DossierAot"); } }
  static long Disque(string d){ if(!Directory.Exists(d)) return 0; var m=Y("Compression").GetMethod("SurDisque",T); return Directory.GetFiles(d,"*",SearchOption.AllDirectories).Sum(x=>(long)m.Invoke(null,new object[]{x})); }
  static int Javas(){ return Process.GetProcesses().Count(p=>{ try{ return p.ProcessName=="java"; }catch{ return false; } }); }
  static void Sorti(double h){ var p=Y("Paper"); var d=p.GetMethod("Lire",T).Invoke(null,new object[]{"26.3"}); var c=d.GetType().GetField("Sorties"); if(c==null) return; var l=(List<DateTime>)c.GetValue(d); if(h<999) l[l.Count-1]=DateTime.UtcNow.AddHours(-h); }
  static async Task Heberger(string nom){ int n=Dit().Count; var t=Stopwatch.StartNew(); A("Demarrer"); bool ok=await Att("ligne",Ligne,120); double s=t.Elapsed.TotalSeconds; var log=File.Exists(dossier+"/logs/latest.log")?new StreamReader(new FileStream(dossier+"/logs/latest.log",FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)).ReadToEnd():""; var v=System.Text.RegularExpressions.Regex.Match(log,@"Loading Paper (26\.3-\d+)").Groups[1].Value;
    Console.WriteLine("LIGNE {0} {1:0.0} s Paper {2} {3} | aot {4}",nom,s,v,ok?"":"PAS EN LIGNE : "+G("detail"),Directory.Exists(Aot)?string.Join(" ",Directory.GetFileSystemEntries(Aot).Select(Path.GetFileName)):"rien"); if(!ok) ko++; await Task.Delay(500); if(ok){ await (Task)A("Arreter",null,false); await Att("arret",Arretee,90); } }
  // Un tour de fond à la fois, comme chaque minute, jusqu'à ce que l'appli n'ait plus rien à faire.
  static async Task Fond(string fini,int s){ var t=Stopwatch.StartNew(); while(t.Elapsed.TotalSeconds<s&&!Dit().Any(x=>x.Contains(fini))){ S("prochainCacheJava",DateTime.Now); await Task.Delay(1500); await Att("fond",()=>!(bool)G("cacheJavaEnCours"),s); } Console.WriteLine("FOND {0:0} s : {1}",t.Elapsed.TotalSeconds,Dit().Any(x=>x.Contains(fini))?fini:"PAS FINI"); if(!Dit().Any(x=>x.Contains(fini))) ko++; }
  static async void Tout(){
    try{
      var ms=Y("MesServeurs"); var s=((IList)ms.GetField("Liste").GetValue(null))[0]; A("ChoisirServeur",s); ((HashSet<string>)G("confianceDonnee")).Add("essai|"+url); await (Task)A("RafraichirInfos"); A("Sonder"); await Att("distant",()=>G("distant")!=null);
      // Ni les sites des plugins, ni l'allègement : seul Paper est essayé.
      Y("Plugins").GetField("enCache",T).SetValue(null,Activator.CreateInstance(Y("Plugins+Releve"))); Y("Plugins").GetField("cacheDu",T).SetValue(null,DateTime.Now); S("prochainAllegement",DateTime.Now.AddDays(1)); S("prochaineMaj",DateTime.Now.AddDays(1));
      string garde=dossier+"/plugins/NE-PAS-METTRE-A-JOUR.txt"; if(cas!="base"&&cas!="retour") { File.Delete(garde); Sorti(double.Parse(E("HEURES")??"1")); }
      ((System.Windows.Forms.Timer)G("minuteurNuage")).Start();
      if(cas=="base"){ File.WriteAllText(garde,""); await Heberger("premier"); await Fond("apide de Paper prêt",400); await Heberger("avec son cache"); File.Delete(garde); }
      if(cas=="prepare"){ long libre=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dossier))).AvailableFreeSpace; await Fond("mis au prochain lancement",500); Console.WriteLine("DISQUE "+(libre-new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dossier))).AvailableFreeSpace)/1000000+" Mo de place en moins, liens comptés "+Disque(Aot+"/prochain")/1000000+", tout aot "+Disque(Aot)/1000000); foreach(var x in new[]{"serveur/versions","serveur/libraries","aot"}) Console.WriteLine("   "+x+" "+Disque(Aot+"/prochain/"+x)/1000000); }
      if(cas=="heberge") await Heberger(E("NOM")??"");
      if(cas=="retour"){ await Heberger("ancien build remis, sans mise à jour"); S("prochainCacheJava",DateTime.Now); await Task.Delay(3000); await Att("fond",()=>!(bool)G("cacheJavaEnCours"),300); Cas("préparation effacée",!Directory.Exists(Aot+"/prochain")); }
      if(cas=="coupe"){ S("prochainCacheJava",DateTime.Now); await Att("extrait",()=>Directory.Exists(Aot+"/essai")||Directory.Exists(Aot+"/prochain/aot/essai"),120); await Task.Delay(int.Parse(E("APRES")??"4000")); await Heberger("cliqué pendant la préparation"); await Fond("mis au prochain lancement",500); }
      if(cas=="jeu"){ S("prochainCacheJava",DateTime.Now); await Att("fond",()=>Directory.Exists(Aot+"/prochain/aot/essai"),120); await Att("java",()=>Javas()>0,60); await Task.Delay(3000); Console.WriteLine("java en marche "+Javas()+", priorité "+string.Join(",",Process.GetProcessesByName("java").Select(p=>p.PriorityClass.ToString())));
        var j=Process.Start(E("JEU"),"8"); var t=Stopwatch.StartNew(); Cas("un jeu s'ouvre : la préparation s'arrête",await Att("cede",()=>Javas()==0&&!(bool)G("cacheJavaEnCours"),30)); Console.WriteLine("CEDE en {0:0.0} s",t.Elapsed.TotalSeconds); S("prochainCacheJava",DateTime.Now); await Task.Delay(1500); Cas("jeu ouvert : elle ne repart pas",!(bool)G("cacheJavaEnCours")); j.WaitForExit(); await Fond("mis au prochain lancement",500); }
      Montrer("Paper|démarrage rapide|cache");
    }catch(Exception e){Console.WriteLine("PLANTE "+e); ko++;}
    Environment.Exit(ko);
  }
  [STAThread] static void Main(string[] a){
    try{ Console.OutputEncoding=new System.Text.UTF8Encoding(false); }catch{} asm=Assembly.LoadFrom(a[0]); tf=Y("FenetrePrincipale"); dossier=a[1]; url="http://127.0.0.1:"+a[2]; cas=a[3];
    ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12; ServicePointManager.DefaultConnectionLimit=16; ServicePointManager.Expect100Continue=false; ServicePointManager.UseNagleAlgorithm=false; System.Threading.ThreadPool.SetMinThreads(24,24);
    Y("Connexion").GetMethod("Charger",T).Invoke(null,null); Y("Connexion").GetField("Url").SetValue(null,url);
    var o=Activator.CreateInstance(Y("Options"),new object[]{new[]{"x","--sans-adresse","--site-essai=1"}}); Y("Options").GetField("Lien").SetValue(o,"cloudex://fond/essai");
    Application.ThreadException+=(x,y)=>Console.WriteLine("EXC "+y.Exception);
    f=Activator.CreateInstance(tf,o); var h=((Form)f).Handle; S("initialise",true);
    var t=new System.Windows.Forms.Timer{Interval=100}; t.Tick+=(x,y)=>{t.Stop();Tout();}; t.Start(); Application.Run();
  }
}
