#!/usr/bin/env python3
# reperes.py <monde> : tronçons par dimension, coffre et support d'armure repères retrouvés, tronçons illisibles
import os,sys,zlib,gzip,struct,json,re
r={}
for d,_,fs in os.walk(sys.argv[1]):
    for f in fs:
        if not f.endswith(".mca"): continue
        p=os.path.join(d,f); rel=os.path.relpath(p,sys.argv[1]).replace(os.sep,"/")
        dim="nether" if "DIM-1/" in rel or "the_nether" in rel else "end" if "DIM1/" in rel or "the_end" in rel else "surface"
        g=os.path.basename(d); b=open(p,"rb").read(); x=r.setdefault(dim,{}); x.setdefault(g,0); x.setdefault("coffre",0); x.setdefault("support",0); x.setdefault("illisibles",0)
        for i in range(min(1024,len(b)//4)):
            o=int.from_bytes(b[i*4:i*4+3],"big")*4096
            if not o: continue
            try:
                n,t=struct.unpack(">IB",b[o:o+5]); c=b[o+5:o+4+n]; c=zlib.decompress(c) if t==2 else gzip.decompress(c) if t==1 else c
            except Exception: x["illisibles"]+=1; continue
            x[g]+=1
            if b"minecraft:diamond" in c and b"minecraft:chest" in c and i==33: x["coffre"]+=1
            if b"Repere" in c: x["support"]+=1
print(json.dumps(r,sort_keys=True))
