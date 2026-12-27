// mono solo.exe <Cloudex.exe> <monde> : MondesSolo.BlocDeMod sur tout le monde, comme Verifier (maxi = 0). « par » : le même code, une région par fil (essai jetable).
using System; using System.Diagnostics; using System.IO; using System.Linq; using System.Reflection; using System.Threading; using System.Threading.Tasks;
static class S { static void Main(string[] a) {
  var t = Assembly.LoadFrom(a[0]).GetType("Cloudex.MondesSolo"); var m = t.GetMethods().First(x => x.Name == "BlocDeMod" && x.GetParameters().Length == 3);
  var p = Process.GetCurrentProcess(); double cpu = p.TotalProcessorTime.TotalMilliseconds; var c = Stopwatch.StartNew(); object r = null;
  if (a.Length < 3) r = m.Invoke(null, new object[] { a[1], 0, CancellationToken.None });
  else Parallel.ForEach(Directory.GetDirectories(a[1]), new ParallelOptions { MaxDegreeOfParallelism = int.Parse(a[2]) }, d => { if (m.Invoke(null, new object[] { d, 0, CancellationToken.None }) != null) r = "mod"; });
  p.Refresh(); Console.WriteLine(Path.GetFileName(a[1]) + " " + c.ElapsedMilliseconds + " ms, cpu " + (int)(p.TotalProcessorTime.TotalMilliseconds - cpu) + " ms, trouvé : " + (r ?? "rien")); } }
