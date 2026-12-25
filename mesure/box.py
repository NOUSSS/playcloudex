# Fausse box, seule sur sa machine (WSL) : UPnP, PCP, NAT-PMP aux vrais ports, réponses retardables. POST /reglage, GET /etat.
import json, re, socket, struct, sys, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
IP = sys.argv[1]; PORT = 5000; EXT = "82.66.1.2"
BASE = {"ssdp": True, "pcp": True, "pmp": True, "annonce": True, "rssdp": 0, "rpmp": 0, "rhttp": 0, "refus": False, "deja": {}}
R = dict(BASE); red = {}; J = []; T0 = time.time()
def note(x): J.append("%.2f %s" % (time.time() - T0, x))
def plus_tard(s, f): (threading.Timer(s, f).start() if s else f())
U = "uuid:11111111-2222-3333-4444-5555555555%02d"; D = "urn:schemas-upnp-org:device:"; S = "urn:schemas-upnp-org:service:"
TYPES = {"upnp:rootdevice": 1, D + "InternetGatewayDevice:1": 1, S + "WANIPConnection:1": 3, D + "WANConnectionDevice:1": 3, D + "WANDevice:1": 2}
def ssdp():
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1); s.bind(("", 1900))
    s.setsockopt(socket.IPPROTO_IP, socket.IP_ADD_MEMBERSHIP, socket.inet_aton("239.255.255.250") + socket.inet_aton(IP))
    while True:
        m, de = s.recvfrom(4096); t = m.decode("ascii", "replace")
        if not t.startswith("M-SEARCH"): continue
        st = re.search(r"(?im)^ST:\s*(\S+)", t); st = st.group(1) if st else ""
        note("ssdp %s %s" % (de[1], st))
        if not R["ssdp"]: continue
        for ty in (TYPES if st == "ssdp:all" else [st] if st in TYPES else []):
            rep = "HTTP/1.1 200 OK\r\nCACHE-CONTROL: max-age=120\r\nEXT:\r\nLOCATION: http://%s:%d/desc.xml\r\nSERVER: Linux UPnP/1.0 essai/1\r\nST: %s\r\nUSN: %s::%s\r\n\r\n" % (IP, PORT, ty, U % TYPES[ty], ty)
            plus_tard(R["rssdp"], lambda rep=rep, de=de: s.sendto(rep.encode(), de))
def pmp():
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM); s.bind(("", 5351)); ip = socket.inet_aton(EXT)
    while True:
        m, de = s.recvfrom(1100); note("5351 v%d op%d n%d" % (m[0], m[1], len(m)))
        rep = lambda b, de=de: plus_tard(R["rpmp"], lambda: s.sendto(b, de))
        if m[0] == 2 and len(m) == 24:
            if R["pcp"] and R["annonce"]: rep(bytes([2, 0x80]) + bytes(22))
            elif R["pmp"] and not R["pcp"]: rep(bytes([0, 0x80, 0, 1]))
        elif m[0] == 2 and len(m) >= 60:
            if not R["pcp"]:
                if R["pmp"]: rep(bytes([0, 0x81, 0, 1]))
                continue
            duree, = struct.unpack(">I", m[4:8]); inte, ext = struct.unpack(">HH", m[40:44]); cle = ("UDP " if m[36] == 17 else "TCP ") + str(ext)
            note("ouvre pcp %s %d" % (cle, duree)); red.pop(cle, None) if duree == 0 else red.__setitem__(cle, [de[0], inte, "pcp"])
            rep(bytes([2, 0x81, 0, 0]) + m[4:8] + bytes(16) + m[24:40] + struct.pack(">HH", inte, ext) + bytes(10) + b"\xff\xff" + ip)
        elif m[0] == 0 and R["pmp"]:
            if m[1] == 0: rep(bytes([0, 128, 0, 0]) + bytes(4) + ip); continue
            inte, ext, duree = struct.unpack(">HHI", m[4:12]); cle = ("UDP " if m[1] == 1 else "TCP ") + str(ext)
            note("ouvre pmp %s %d" % (cle, duree)); red.pop(cle, None) if duree == 0 else red.__setitem__(cle, [de[0], inte, "pmp"])
            rep(bytes([0, 128 + m[1], 0, 0]) + bytes(4) + struct.pack(">HHI", inte, ext, duree))
def dev(ty, n, serv, sous): return "<device><deviceType>%s%s:1</deviceType><friendlyName>Box</friendlyName><manufacturer>e</manufacturer><modelName>e</modelName><modelNumber>1</modelNumber><serialNumber>1</serialNumber><UDN>%s</UDN><serviceList>%s</serviceList>%s</device>" % (D, ty, U % n, serv, "<deviceList>%s</deviceList>" % sous if sous else "")
def ser(ty, id): return "<service><serviceType>%s%s:1</serviceType><serviceId>urn:upnp-org:serviceId:%s</serviceId><controlURL>/ctl/%s</controlURL><eventSubURL>/evt/%s</eventSubURL><SCPDURL>/%s.xml</SCPDURL></service>" % (S, ty, id, id, id, id)
DESC = '<?xml version="1.0"?><root xmlns="urn:schemas-upnp-org:device-1-0"><specVersion><major>1</major><minor>0</minor></specVersion>' + dev("InternetGatewayDevice", 1, ser("Layer3Forwarding", "L3"), dev("WANDevice", 2, ser("WANCommonInterfaceConfig", "WANCfg"), dev("WANConnectionDevice", 3, ser("WANIPConnection", "IPConn"), ""))) + "</root>"
def var(n, ty="string", ev="no"): return '<stateVariable sendEvents="%s"><name>%s</name><dataType>%s</dataType></stateVariable>' % (ev, n, ty)
def act(n, ins, outs): return "<action><name>%s</name><argumentList>%s</argumentList></action>" % (n, "".join("<argument><name>%s</name><direction>%s</direction><relatedStateVariable>%s</relatedStateVariable></argument>" % (a, d, v) for d, l in (("in", ins), ("out", outs)) for a, v in l))
M = {"NewRemoteHost": "RemoteHost", "NewExternalPort": "ExternalPort", "NewProtocol": "PortMappingProtocol", "NewInternalPort": "InternalPort", "NewInternalClient": "InternalClient", "NewEnabled": "PortMappingEnabled", "NewPortMappingDescription": "PortMappingDescription", "NewLeaseDuration": "PortMappingLeaseDuration"}
c = list(M.items()); cl = c[:3]; va = c[3:]
def scpd(actions, vars): return '<?xml version="1.0"?><scpd xmlns="urn:schemas-upnp-org:service-1-0"><specVersion><major>1</major><minor>0</minor></specVersion><actionList>%s</actionList><serviceStateTable>%s</serviceStateTable></scpd>' % (actions, vars)
IPC = scpd(act("GetExternalIPAddress", [], [("NewExternalIPAddress", "ExternalIPAddress")]) + act("GetNATRSIPStatus", [], [("NewRSIPAvailable", "RSIPAvailable"), ("NewNATEnabled", "NATEnabled")])
  + act("GetConnectionTypeInfo", [], [("NewConnectionType", "ConnectionType"), ("NewPossibleConnectionTypes", "PossibleConnectionTypes")])
  + act("GetStatusInfo", [], [("NewConnectionStatus", "ConnectionStatus"), ("NewLastConnectionError", "LastConnectionError"), ("NewUptime", "Uptime")])
  + act("AddPortMapping", c, []) + act("DeletePortMapping", cl, []) + act("GetSpecificPortMappingEntry", cl, va) + act("GetGenericPortMappingEntry", [("NewPortMappingIndex", "PortMappingNumberOfEntries")], c),
  var("ConnectionType") + var("PossibleConnectionTypes", ev="yes") + var("ConnectionStatus", ev="yes") + var("Uptime", "ui4") + var("LastConnectionError") + var("RSIPAvailable", "boolean") + var("NATEnabled", "boolean")
  + var("ExternalIPAddress", ev="yes") + var("PortMappingNumberOfEntries", "ui2", "yes") + var("PortMappingEnabled", "boolean") + var("PortMappingLeaseDuration", "ui4") + var("RemoteHost") + var("ExternalPort", "ui2") + var("InternalPort", "ui2") + var("PortMappingProtocol") + var("InternalClient") + var("PortMappingDescription"))
L3 = scpd(act("GetDefaultConnectionService", [], [("NewDefaultConnectionService", "DefaultConnectionService")]), var("DefaultConnectionService", ev="yes")); CFG = scpd(act("GetCommonLinkProperties", [], [("NewWANAccessType", "WANAccessType")]), var("WANAccessType"))
class H(BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    def log_message(self, *a): pass
    def rep(self, t, code=200, ty='text/xml; charset="utf-8"', **h):
        b = t.encode(); self.send_response(code); self.send_header("Content-Type", ty); self.send_header("Content-Length", str(len(b)))
        for k, v in h.items(): self.send_header(k, v)
        self.end_headers(); self.wfile.write(b)
    def do_GET(self):
        if self.path == "/etat": return self.rep(json.dumps({"red": red, "journal": J}), ty="application/json")
        note("GET " + self.path); time.sleep(R["rhttp"])
        t = {"/desc.xml": DESC, "/IPConn.xml": IPC, "/L3.xml": L3, "/WANCfg.xml": CFG}.get(self.path)
        self.rep(t or "", 200 if t else 404)
    def do_SUBSCRIBE(self): note("SUBSCRIBE " + self.path); self.rep("", SID="uuid:99999999-2222-3333-4444-555555555501", TIMEOUT="Second-300")
    def do_UNSUBSCRIBE(self): self.rep("")
    def do_POST(self):
        global R, red, J, T0
        b = self.rfile.read(int(self.headers.get("Content-Length", 0))).decode()
        if self.path == "/reglage": R = {**BASE, **json.loads(b)}; red = dict(R["deja"]); J = []; T0 = time.time(); return self.rep("ok")
        a = self.headers.get("SOAPAction", "").strip('"').split("#")[-1]; g = lambda n: (re.search("<%s[^>]*>([^<]*)</%s>" % (n, n), b) or [0, ""])[1]
        cle = g("NewProtocol") + " " + g("NewExternalPort"); note("SOAP %s %s" % (a, cle)); time.sleep(R["rhttp"])
        ok = lambda ch: self.rep('<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body><u:%sResponse xmlns:u="%sWANIPConnection:1">%s</u:%sResponse></s:Body></s:Envelope>' % (a, S, "".join("<%s>%s</%s>" % (k, v, k) for k, v in ch), a))
        err = lambda n: self.rep('<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body><s:Fault><faultcode>s:Client</faultcode><faultstring>UPnPError</faultstring><detail><UPnPError xmlns="urn:schemas-upnp-org:control-1-0"><errorCode>%d</errorCode><errorDescription>x</errorDescription></UPnPError></detail></s:Fault></s:Body></s:Envelope>' % n, 500)
        ent = lambda e: [("NewInternalPort", e[1]), ("NewInternalClient", e[0]), ("NewEnabled", 1), ("NewPortMappingDescription", e[2]), ("NewLeaseDuration", 0)]
        if a == "GetExternalIPAddress": return ok([("NewExternalIPAddress", EXT)])
        if a == "GetNATRSIPStatus": return ok([("NewRSIPAvailable", 0), ("NewNATEnabled", 1)])
        if a == "GetConnectionTypeInfo": return ok([("NewConnectionType", "IP_Routed"), ("NewPossibleConnectionTypes", "IP_Routed")])
        if a == "GetStatusInfo": return ok([("NewConnectionStatus", "Connected"), ("NewLastConnectionError", "ERROR_NONE"), ("NewUptime", 1000)])
        if a == "GetSpecificPortMappingEntry": return ok(ent(red[cle])) if cle in red else err(714)
        if a == "GetGenericPortMappingEntry":
            l = list(red.items()); i = int(g("NewPortMappingIndex") or 0)
            if i >= len(l): return err(713)
            p, e = l[i][0].split(" "); return ok([("NewRemoteHost", ""), ("NewExternalPort", e), ("NewProtocol", p)] + ent(l[i][1]))
        if a == "AddPortMapping":
            if R["refus"]: return err(501)
            red[cle] = [g("NewInternalClient"), int(g("NewInternalPort")), g("NewPortMappingDescription")]; note("ouvre upnp " + cle); return ok([])
        if a == "DeletePortMapping": return ok([]) if red.pop(cle, None) else err(714)
        err(401)
for f in (ssdp, pmp): threading.Thread(target=f, daemon=True).start()
ThreadingHTTPServer(("", PORT), H).serve_forever()
