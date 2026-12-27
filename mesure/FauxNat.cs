// À la place de l'objet UPnP de Windows (HNetCfg.NATUPnP), qui ne voit pas la fausse box de ces machines : la liste apparaît après NAT_DELAI s (vide : jamais).
using System; using System.Collections.Generic; using System.IO; using System.Runtime.InteropServices;
[ComVisible(true), Guid("6B1F0C52-7D7E-4B7B-9B57-3A0E3C1D9A11"), ProgId("Cloudex.FauxNat"), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class FauxNat { readonly DateTime ne = DateTime.UtcNow; static readonly Liste liste = new Liste();
  public static void Noter(string t) { lock (liste) File.AppendAllText(Environment.GetEnvironmentVariable("NAT_JOURNAL"), t + "\r\n"); }
  public object StaticPortMappingCollection { get { string d = Environment.GetEnvironmentVariable("NAT_DELAI"); return string.IsNullOrEmpty(d) || (DateTime.UtcNow - ne).TotalSeconds < double.Parse(d) ? null : liste; } } }
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Liste { readonly Dictionary<string, Entree> e = new Dictionary<string, Entree>();
  public object this[int externe, string proto] { get { Entree x; if (!e.TryGetValue(proto + externe, out x)) throw new FileNotFoundException(); return x; } }
  public object Add(int externe, string proto, int interne, string client, bool actif, string desc) { FauxNat.Noter("Add " + proto + " " + externe); return e[proto + externe] = new Entree { InternalClient = client, Description = desc, ExternalIPAddress = "82.66.1.2" }; }
  public void Remove(int externe, string proto) { FauxNat.Noter("Remove " + proto + " " + externe); e.Remove(proto + externe); } }
[ComVisible(true), ClassInterface(ClassInterfaceType.AutoDispatch)]
public class Entree { public string InternalClient { get; set; } public string Description { get; set; } public string ExternalIPAddress { get; set; } }
