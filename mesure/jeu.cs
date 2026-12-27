// Un « jeu » : fenêtre visible, 60 images par seconde, 2 fils de calcul de 6 ms par image. jeu <secondes> [fichier] : retard des images.
using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using System.Threading; using System.Windows.Forms;
static class Jeu {
  static void Calcul(double ms){ var t=Stopwatch.StartNew(); double x=1; while(t.Elapsed.TotalMilliseconds<ms) for(int i=0;i<200;i++) x=Math.Sqrt(x+i); }
  // Un travail fixe, pas une durée fixe : un processeur partagé l'allonge.
  static long tours; static double puits; static void Travail(long n){ double x=1; for(long i=0;i<n;i++) x=Math.Sqrt(x+i); puits=x; }
  [System.Runtime.InteropServices.DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint p);
  [STAThread] static void Main(string[] a){ timeBeginPeriod(1); int s=int.Parse(a[0]); var f=new Form{Text="Jeu d'essai",Width=640,Height=480}; f.Show();
    Calcul(200); var t0=Stopwatch.StartNew(); Travail(20000000); double parMs=20000000/t0.Elapsed.TotalMilliseconds; tours=(long)(parMs*6);
    var v=new List<double>(); var depart=new Barrier(3); bool fin=false; for(int k=0;k<2;k++) new Thread(()=>{ while(true){ depart.SignalAndWait(); if(fin) return; Travail(tours); depart.SignalAndWait(); } }){IsBackground=true}.Start();
    var t=Stopwatch.StartNew(); while(t.Elapsed.TotalSeconds<s){ double d=t.Elapsed.TotalMilliseconds; depart.SignalAndWait(); depart.SignalAndWait(); Application.DoEvents(); double e=t.Elapsed.TotalMilliseconds-d; v.Add(e); if(e<16.6) Thread.Sleep((int)(16.6-e)); }
    v.Sort(); string r=string.Format("{0} images, calcul médian {1:0.0} ms, 99 % {2:0.0}, 99,9 % {3:0.0}, pire {4:0.0}, plus de 16,6 ms : {5}",v.Count,v[v.Count/2],v[v.Count*99/100],v[v.Count*999/1000],v[v.Count-1],v.Count(x=>x>16.6));
    if(a.Length>1) File.WriteAllText(a[1],r); else Console.WriteLine(r); }
}
