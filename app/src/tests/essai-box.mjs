// Fausse box pour essai-box.cs : répond en UPnP (SSDP + description + SOAP), PCP et NAT-PMP sur
// 127.0.0.1, selon le réglage reçu par POST /reglage. GET /etat rend les redirections et les requêtes.
// Joue aussi l'aiguilleur du relais pour la sonde UDP (poignée de main « cloudex-sonde.<port>.<nonce> »
// sur <port aiguilleur> : paquet UDP renvoyé à 127.0.0.1:<port>, sauf si POST /reglage {"sondeMuette":true}).
// Usage : node essai-box.mjs <port SSDP> <port PCP/NAT-PMP> <port HTTP> <port aiguilleur>
import dgram from "node:dgram";
import http from "node:http";
import net from "node:net";

const [portSsdp, portPmp, portHttp, portAiguilleur] = process.argv.slice(2).map(Number);
let reglage = {};
let redirections = {};   // "TCP 25602" → { client, interne, desc, duree, methode }
let journal = [];
const remettre = (r) => { reglage = { upnp: true, pcp: true, pmp: true, ip: "82.66.1.2", ...r }; redirections = { ...(r.deja || {}) }; journal = []; };
remettre({});

const ssdp = dgram.createSocket("udp4");
ssdp.on("message", (m, de) => {
  if (!reglage.upnp || !/^M-SEARCH/.test(m.toString())) return;
  journal.push("ssdp");
  const rep = "HTTP/1.1 200 OK\r\nST: urn:schemas-upnp-org:device:InternetGatewayDevice:1\r\nLOCATION: http://127.0.0.1:" + portHttp + "/desc.xml\r\n\r\n";
  ssdp.send(rep, de.port, de.address);
});
ssdp.bind(portSsdp, "127.0.0.1");

const desc = `<?xml version="1.0"?><root xmlns="urn:schemas-upnp-org:device-1-0"><device><deviceList><device><deviceList><device>
<serviceList><service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><controlURL>/ctl/IPConn</controlURL></service></serviceList>
</device></deviceList></device></deviceList></device></root>`;
const champ = (corps, nom) => (corps.match(new RegExp("<" + nom + ">([^<]*)</" + nom + ">")) || [])[1];
const soapRep = (action, champs) => `<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body><u:${action}Response xmlns:u="urn:schemas-upnp-org:service:WANIPConnection:1">` +
  Object.entries(champs).map(([k, v]) => `<${k}>${v}</${k}>`).join("") + `</u:${action}Response></s:Body></s:Envelope>`;
const soapErr = (code, texte) => `<?xml version="1.0"?><s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body><s:Fault><detail><UPnPError xmlns="urn:schemas-upnp-org:control-1-0"><errorCode>${code}</errorCode><errorDescription>${texte}</errorDescription></UPnPError></detail></s:Fault></s:Body></s:Envelope>`;

http.createServer((q, r) => {
  let corps = "";
  q.on("data", (d) => (corps += d));
  q.on("end", () => {
    if (q.url === "/reglage") { remettre(JSON.parse(corps)); return r.end("ok"); }
    if (q.url === "/etat") { r.setHeader("content-type", "application/json"); return r.end(JSON.stringify({ redirections, journal })); }
    // Le Worker (/direct/essai) : se connecte au port d'ici et vérifie le mot ; réponse en deux morceaux.
    if (q.url === "/direct/essai") {
      const d = JSON.parse(corps);
      const c = net.connect(d.port, "127.0.0.1");
      let recu = "";
      c.on("data", (x) => (recu += x));
      c.on("error", () => {});
      c.on("close", () => {
        const texte = JSON.stringify({ ok: true, joignable: !reglage.boxFermee && recu.trim() === d.mot, ip: "82.66.1.2", fai: "orange", note: "é" });
        r.writeHead(200, { "content-type": "application/json" }); r.write(texte.slice(0, 30)); setTimeout(() => r.end(texte.slice(30)), 30);
      });
      return;
    }
    if (q.url === "/desc.xml") return r.end(desc);
    if (q.url !== "/ctl/IPConn") { r.statusCode = 404; return r.end(); }
    const action = (q.headers.soapaction || "").replace(/"/g, "").split("#")[1];
    journal.push("soap " + action);
    const cle = champ(corps, "NewProtocol") + " " + champ(corps, "NewExternalPort");
    const erreur = (code, t) => { r.statusCode = 500; r.end(soapErr(code, t)); };
    if (action === "GetExternalIPAddress") return r.end(soapRep(action, { NewExternalIPAddress: reglage.ip }));
    if (action === "GetSpecificPortMappingEntry") {
      const e = redirections[cle];
      if (!e) return erreur(714, "NoSuchEntryInArray");
      return r.end(soapRep(action, { NewInternalPort: e.interne, NewInternalClient: e.client, NewEnabled: 1, NewPortMappingDescription: e.desc, NewLeaseDuration: e.duree }));
    }
    if (action === "AddPortMapping") {
      const duree = Number(champ(corps, "NewLeaseDuration"));
      if (reglage.permanentSeulement && duree !== 0) return erreur(725, "OnlyPermanentLeasesSupported");
      const deja = redirections[cle];
      if (deja && deja.client !== champ(corps, "NewInternalClient")) return erreur(718, "ConflictInMappingEntry");
      redirections[cle] = { client: champ(corps, "NewInternalClient"), interne: Number(champ(corps, "NewInternalPort")), desc: champ(corps, "NewPortMappingDescription"), duree, methode: "upnp" };
      return r.end(soapRep(action, {}));
    }
    if (action === "DeletePortMapping") { delete redirections[cle]; return r.end(soapRep(action, {})); }
    erreur(401, "Invalid Action");
  });
}).listen(portHttp, "127.0.0.1");

const pmp = dgram.createSocket("udp4");
pmp.on("message", (m, de) => {
  const rep = (b) => pmp.send(b, de.port, de.address);
  const ip = reglage.ip.split(".").map(Number);
  if (m[0] === 2 && m.length >= 60) {
    if (!reglage.pcp) { if (reglage.pmp) rep(Buffer.from([0, 0x81, 0, 1])); return; }   // NAT-PMP seul : « version non prise en charge »
    const duree = m.readUInt32BE(4), proto = m[36] === 17 ? "UDP" : "TCP", interne = m.readUInt16BE(40);
    let externe = m.readUInt16BE(42);
    const nonce = m.subarray(24, 36).toString("hex");
    journal.push("pcp " + proto + " " + externe + " " + duree + " " + nonce);
    if (reglage.pcpAutrePort && duree > 0) externe += 1;
    if (duree === 0) delete redirections[proto + " " + externe];
    else redirections[proto + " " + externe] = { client: "127.0.0.1", interne, desc: "pcp", duree, methode: "pcp" };
    const b = Buffer.alloc(60);
    b[0] = 2; b[1] = 0x81; b[3] = 0;
    b.writeUInt32BE(duree, 4);
    m.copy(b, 24, 24, 40);
    b.writeUInt16BE(interne, 40); b.writeUInt16BE(externe, 42);
    b[54] = b[55] = 0xff; b.set(ip, 56);
    return rep(b);
  }
  if (m[0] === 0 && reglage.pmp) {
    if (m[1] === 0) { const b = Buffer.alloc(12); b[1] = 128; b.set(ip, 8); return rep(b); }
    const proto = m[1] === 1 ? "UDP" : "TCP", interne = m.readUInt16BE(4), externe = m.readUInt16BE(6), duree = m.readUInt32BE(8);
    journal.push("pmp " + proto + " " + interne + " " + externe + " " + duree);
    if (duree === 0) { for (const k of Object.keys(redirections)) if (redirections[k].methode === "pmp" && redirections[k].interne === interne) delete redirections[k]; }
    else redirections[proto + " " + externe] = { client: "127.0.0.1", interne, desc: "pmp", duree, methode: "pmp" };
    const b = Buffer.alloc(16);
    b[1] = 128 + m[1];
    b.writeUInt16BE(interne, 8); b.writeUInt16BE(duree === 0 ? 0 : externe, 10); b.writeUInt32BE(duree, 12);
    return rep(b);
  }
});
pmp.bind(portPmp, "127.0.0.1");

net.createServer((c) => {
  c.once("data", (d) => {
    const m = /cloudex-sonde\.(\d+)\.([0-9a-f]{32})/.exec(d.toString("latin1"));
    if (m && !reglage.sondeMuette) pmp.send(Buffer.from("cloudex-sonde " + m[2]), Number(m[1]), "127.0.0.1");
    if (m) journal.push("sonde " + m[1]);
    const texte = Buffer.from(JSON.stringify({ ok: !!m }));
    c.end(Buffer.concat([Buffer.from([texte.length + 2, 0, texte.length]), texte]));
  });
}).listen(portAiguilleur, "127.0.0.1");
