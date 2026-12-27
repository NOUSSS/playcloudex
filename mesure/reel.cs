// Palworld.Installer entier, avec le vrai Steam : durée et journal.
using System; using System.Diagnostics; using System.IO; using System.Reflection; using System.Text;
class Reel
{
    static void Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
        var t = Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cloudex.exe")).GetType("Cloudex.Palworld");
        Action<string> journal = l => { if (!l.Contains("Update state")) Console.WriteLine("   " + l); };
        Action<string, long, long> progres = (a, b, c) => { };
        var duree = Stopwatch.StartNew();
        try { t.GetMethod("Installer").Invoke(null, new object[] { journal, progres }); }
        catch (TargetInvocationException ex) { Console.WriteLine("   ERREUR " + ex.InnerException.Message); }
        Console.WriteLine("Installer " + duree.Elapsed.TotalSeconds.ToString("0.00") + " s");
    }
}
