#!/usr/bin/env python3
# Ce que mcs laisse passer mais que le csc du .NET Framework (C# 5) refuse : await dans un catch ou
# un finally, $"…", ?., nameof. Et ArrayList : DeserializeObject rend les tableaux en object[], donc
# « as ArrayList » y vaut toujours null, sans erreur (Val.Liste lit les deux). Usage : verif-csharp5.py <dossier app/src>
import re, sys, os
dossier = sys.argv[1]
fautes = 0
for nom in sorted(os.listdir(dossier)):
    if not nom.endswith(".cs"):
        continue
    t = open(os.path.join(dossier, nom), encoding="utf-8-sig").read()
    # Chaînes et commentaires remplacés par des espaces (positions gardées).
    propre = re.sub(r'@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])\'|//[^\n]*|/\*.*?\*/', lambda m: re.sub(r"[^\n]", " ", m.group(0)), t, flags=re.S)
    ligne = lambda i: t.count("\n", 0, i) + 1
    for m in re.finditer(r"\b(catch|finally)\b\s*(\([^)]*\))?\s*(when\s*\([^)]*\))?\s*\{", propre):
        i, prof = m.end(), 1
        while prof and i < len(propre):
            prof += {"{": 1, "}": -1}.get(propre[i], 0)
            i += 1
        for a in re.finditer(r"\bawait\b", propre[m.end():i]):
            print("%s:%d : await dans un %s (refusé par C# 5)" % (nom, ligne(m.end() + a.start()), m.group(1)))
            fautes += 1
    for motif, quoi in ((r'\$"', '$"…"'), (r"\w\?\.\w", "?."), (r"\bnameof\s*\(", "nameof")):
        for a in re.finditer(motif, re.sub(r'"(?:\\.|[^"\\\n])*"', lambda m: " " * len(m.group(0)), re.sub(r"//[^\n]*", "", t))):
            print("%s:%d : %s (refusé par C# 5)" % (nom, ligne(a.start()), quoi))
            fautes += 1
    for a in re.finditer(r"\bArrayList\b", propre):
        print("%s:%d : ArrayList (un tableau JSON lu ainsi peut valoir null sans erreur : Val.Liste)" % (nom, ligne(a.start())))
        fautes += 1
sys.exit(1 if fautes else 0)
