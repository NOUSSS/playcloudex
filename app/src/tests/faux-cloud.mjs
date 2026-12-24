import http from "node:http"; import {gzipSync} from "node:zlib"; import {createHash, randomBytes} from "node:crypto";
const mode=process.argv[3]||"", objets=new Map(), fichiers={"app/ui/index.html":{h:"0".repeat(64)}}, rates=new Map(); let max=0,en=0;
for(let i=0;i<323;i++){const b=i===5?Buffer.alloc(0):randomBytes(1000+i*200);const h=createHash("sha256").update(b).digest("hex");objets.set(h,gzipSync(b));fichiers[(i<3?"app/bin/d":"app/java/lib/f")+i]={h,t:b.length};}
const cible=fichiers["app/java/lib/f100"].h;
http.createServer((q,r)=>{ if(q.headers["x-admin"]!=="cle"||q.headers["x-salon"]!=="appli"){r.statusCode=403;return r.end();}
 if(q.url==="/appli")return r.end(JSON.stringify({version:145,fichiers}));
 if(q.url==="/bilan"){return r.end("ensemble au plus : "+max);}
 const h=q.url.split("/").pop(); en++;max=Math.max(max,en);
 setTimeout(()=>{en--;
  if(h===cible&&mode==="absent"){r.statusCode=404;return r.end("{}");}
  if(h===cible&&mode==="abime")return r.end(gzipSync("autre"));
  if(mode==="hoquet"&&(rates.get(h)||0)<1&&h[0]==="a"){rates.set(h,1);r.statusCode=500;return r.end();}
  r.end(objets.get(h));},100);
}).listen(+process.argv[2]);
