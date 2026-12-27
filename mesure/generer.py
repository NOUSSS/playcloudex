#!/usr/bin/env python3
# generer.py <version> <java> <dossier> <port> : un vrai monde du serveur de Mojang, avec Nether et End, et des repères à retrouver après l'import
import os,subprocess,sys,time,shutil,threading
v,java,d,port,jar=sys.argv[1:6]; os.makedirs(d,exist_ok=True)
shutil.copy(jar,d+"/s.jar"); open(d+"/eula.txt","w").write("eula=true\n")
open(d+"/server.properties","w").write(f"server-ip=127.0.0.1\nserver-port={port}\nlevel-seed=4242\nonline-mode=false\nview-distance=8\nspawn-protection=0\nmax-tick-time=-1\ngamemode=survival\ndifficulty=hard\n")
env={k:x for k,x in os.environ.items() if k not in("JAVA_TOOL_OPTIONS","_JAVA_OPTIONS")}
p=subprocess.Popen([java,"-Xmx2G","-jar","s.jar","nogui"],cwd=d,env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
pret=threading.Event(); L=[]
def lire():
    for l in p.stdout:
        L.append(l)
        if "Done (" in l: pret.set()
threading.Thread(target=lire).start()
if not pret.wait(300): print("ECHEC","".join(L[-20:])); p.kill(); sys.exit(1)
def c(x): p.stdin.write(x+"\n"); p.stdin.flush()
objet='{Slot:0b,id:"minecraft:diamond",Count:7b}' if v in("1.12.2","1.16.5","1.20.4") else '{Slot:0b,id:"minecraft:diamond",count:7}'
if v!="1.12.2":
    for dim in ("overworld","the_nether","the_end"):
        for x in (-256,0):
            for z in (-256,0): c(f"execute in minecraft:{dim} run forceload add {x} {z} {x+255} {z+255}")
    time.sleep(int(os.environ.get("ATTENTE","150")))
    for dim in ("overworld","the_nether","the_end"):
        c(f"execute in minecraft:{dim} run setblock 20 100 20 minecraft:chest{{Items:[{objet}]}}")
        c(f"execute in minecraft:{dim} run summon minecraft:armor_stand 21 101 21 {{CustomName:'\"Repere {dim}\"',NoGravity:1b,Invulnerable:1b}}")
        c(f"execute in minecraft:{dim} run forceload remove all")
else:
    c("setworldspawn 20 100 20"); time.sleep(3); c("save-all"); time.sleep(2); c("stop"); p.wait(); p=subprocess.Popen(p.args,cwd=d,env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True); pret.clear(); threading.Thread(target=lire).start(); pret.wait(200); time.sleep(5)
    c("setblock 20 100 20 minecraft:chest 0 replace {Items:[%s]}"%objet); c('summon minecraft:armor_stand 21 101 21 {CustomName:"Repere overworld",NoGravity:1b,Invulnerable:1b}')
c("gamerule keepInventory true"); c("time set 5000"); c("scoreboard objectives add essai dummy"); c("scoreboard players set Repere essai 42"); time.sleep(3); c("save-all flush" if v!="1.12.2" else "save-all"); time.sleep(20); c("stop"); p.wait()
print(v,"ok",[l for l in L if "rror" in l or "Unknown" in l][:5])
