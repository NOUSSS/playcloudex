// Le vrai chemin d'import de Cloudex.exe (réflexion) : Verifier, Copier, PremierLancement, avec le vrai Paper.
// import.exe <Cloudex.exe> <monde> <dossier serveur prêt> <version> [secondes avant d'annuler]
using System; using System.Diagnostics; using System.Linq; using System.Reflection; using System.Threading; using System.Collections.Generic; using System.IO;
static class Import {
  const BindingFlags B = BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
  static object App(Type t,string m,object o,params object[] a){ var x=t.GetMethods(B).First(q=>q.Name==m&&q.GetParameters().Length==a.Length); try{ return x.Invoke(o,a);}catch(TargetInvocationException e){ throw e.InnerException; } }
  static int Main(string[] a){ Console.OutputEncoding=new System.Text.UTF8Encoding(false);
    var asm=Assembly.LoadFrom(Path.GetFullPath(a[0])); var M=asm.GetType("Cloudex.MondesSolo",true); var C=asm.GetType("Cloudex.Creation",true); string temp=Path.GetFullPath(a[2]);
    var src=new CancellationTokenSource(); var S=Stopwatch.StartNew(); double v=0,k=0,t0=0;
    try {
      var d=(Dictionary<string,object>)App(M,"Verifier",null,a[1],a[3],src.Token); v=S.Elapsed.TotalSeconds;
      var c=Activator.CreateInstance(C); Action<string,object> met=(n,x)=>C.GetField(n,B).SetValue(c,x);
      met("Id","essai-import"); met("Nom","Essai"); met("Version",a[3]); met("Bedrock",false); met("SourceMinecraft",d["chemin"]); met("Etape",(Action<string,string,long,long>)((e,x,f,n)=>{})); met("Annulation",src.Token);
      App(M,"Regler",null,d["chemin"],C.GetField("Reglages",B).GetValue(c)); App(C,"Preparer",c,temp);
      App(M,"Copier",null,d["chemin"],temp,(Action<long,long>)((f,n)=>{}),src.Token); k=S.Elapsed.TotalSeconds;
      if(a.Length>4) src.CancelAfter((int)(double.Parse(a[4],System.Globalization.CultureInfo.InvariantCulture)*1000));
      App(C,"PremierLancement",c,temp,null); t0=S.Elapsed.TotalSeconds;
      Console.WriteLine("reussi {0} : verifier {1:0.0} copier {2:0.0} lancement-arret {3:0.0} total {4:0.0}",d["version"],v,k-v,t0-k,t0); return 0;
    } catch(Exception e){ Console.WriteLine("ECHEC {0:0.0} s {1} {2}",S.Elapsed.TotalSeconds,e.GetType().Name,e.Message); return 1; } } }
