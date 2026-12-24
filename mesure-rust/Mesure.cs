using System;using System.IO;using System.IO.Compression;using System.Security.Cryptography;using System.Text;using System.Diagnostics;using System.Linq;using System.Threading.Tasks;
static class M{
 static string Sha(Func<SHA256> f,byte[] o){using(var s=f()){var b=new StringBuilder();foreach(byte x in s.ComputeHash(o))b.Append(x.ToString("x2"));return b.ToString();}}
 static byte[] Gz(byte[] o){using(var m=new MemoryStream()){using(var g=new GZipStream(m,CompressionLevel.Fastest,true))g.Write(o,0,o.Length);return m.ToArray();}}
 static void Main(string[] a){if(a.Length==0)return;
  if(a[0]=="donnees"){Directory.CreateDirectory(a[1]);var r=new Random(7);for(int i=0;i<24;i++)using(var f=File.Create(Path.Combine(a[1],"r."+i+".mca"))){f.Write(new byte[8192],0,8192);for(int k=0;k<1024;k++){int n=5500+r.Next(4500);var b=new byte[(n+4095)/4096*4096];var c=new byte[n];r.NextBytes(c);Buffer.BlockCopy(c,0,b,0,n);f.Write(b,0,b.Length);}}return;}
  var l=Directory.GetFiles(a[0]);double mo=l.Sum(x=>new FileInfo(x).Length)/1048576.0;var u=File.ReadAllBytes(l[0]);double m=u.Length/1048576.0;
  Func<SHA256> actuel=SHA256.Create,natif=()=>new SHA256Cng();Console.WriteLine(actuel().GetType().FullName+" ; memes empreintes : "+(Sha(actuel,u)==Sha(natif,u)));
  foreach(var f in new[]{actuel,natif}){var t=Stopwatch.StartNew();for(int i=0;i<8;i++)Sha(f,u);Console.WriteLine((f==actuel?"C# sha256 actuel : ":"C# sha256 de Windows (Cng) : ")+(8*m/t.Elapsed.TotalSeconds).ToString("0")+" Mo/s");}
  {var t=Stopwatch.StartNew();int n=0;for(int i=0;i<8;i++)n=Gz(u).Length;Console.WriteLine("C# gzip rapide : "+(8*m/t.Elapsed.TotalSeconds).ToString("0")+" Mo/s ("+n+" octets)");}
  int nb=Math.Max(1,Math.Min(8,Environment.ProcessorCount/2));
  foreach(var f in new[]{actuel,natif})for(int e=0;e<3;e++){if(Directory.Exists(a[1]))Directory.Delete(a[1],true);Directory.CreateDirectory(a[1]);var t=Stopwatch.StartNew();
   Parallel.ForEach(l,new ParallelOptions{MaxDegreeOfParallelism=nb},p=>{var o=File.ReadAllBytes(p);var h=Sha(f,o);using(var s=File.Create(Path.Combine(a[1],h+".gz")))using(var g=new GZipStream(s,CompressionLevel.Fastest))g.Write(o,0,o.Length);});
   Console.WriteLine((f==actuel?"C# actuel":"C# + Cng")+", preparation de "+mo.ToString("0")+" Mo ("+nb+" a la fois) : "+t.ElapsedMilliseconds+" ms");}
 }}
