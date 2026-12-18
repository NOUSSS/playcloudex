#!/usr/bin/env python3
# Carte de Palpagos pour l'Utilitaire : où apparaît chaque pal (jour et nuit) et les repères du jeu
# (donjons, pals Alpha, tours, voyage rapide, marchands, statues, minerais…). Sources publiques de
# paldb.cc : la table du jeu DT_PaldexDistributionData (celle de l'écran Paldex, ~20 Mo) et
# js/map_data_fr.js (repères, lus comme du JSON, jamais exécutés). Fichiers gardés dans --cache.
# Sortie : site/utilitaire-palworld-carte.json. Positions en fractions de la carte de 8192 px
# (comme la carte des serveurs) : zones des pals sur une grille de 256 × 256, repères sur 4096.
#   python3 -I site/outils/releve-carte-palworld.py [--frais] [--cache DOSSIER]
import html, json, os, re, sys, time, urllib.request

UA = "Mozilla/5.0 (X11; Linux x86_64) cloudex-utilitaire (releve occasionnel)"
args = sys.argv[1:]
CACHE = args[args.index("--cache") + 1] if "--cache" in args else "/tmp/paldb/carte"
FRAIS = "--frais" in args
SORTIE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "utilitaire-palworld-carte.json")
os.makedirs(CACHE, exist_ok=True)

def lire(url, nom):
    f = os.path.join(CACHE, nom)
    if FRAIS or not os.path.exists(f):
        t = urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA}), timeout=120).read()
        open(f, "wb").write(t)
        time.sleep(1)
    return open(f, encoding="utf-8").read()

# Même repère que la carte des serveurs (site/serveur.html, surCarte) : gauche vient de l'axe Y du monde,
# haut de l'axe X.
MIN_X, MIN_Y, TAILLE = -1099400, -724400, 1448800
def fraction(X, Y):
    g, h = (Y - MIN_Y) / TAILLE, 1 - (X - MIN_X) / TAILLE
    return (g, h) if 0 <= g < 1 and 0 <= h < 1 else None
texte = lambda s: re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", s or ""))).strip()

# --- Zones des pals : cases de 32 px de la carte de 8192 px, en texte (« 0a3f » = case 10, 63).
table = json.loads(lire("https://paldb.cc/DataTable/UI/DT_PaldexDistributionData.json", "DT_PaldexDistributionData.json"))[0]["Rows"]
def cases(liste):
    s = set()
    for p in liste or []:
        f = fraction(p["X"], p["Y"])
        if f: s.add("%02x%02x" % (int(f[0] * 256), int(f[1] * 256)))
    return "".join(sorted(s))
zones = {}
for pid, r in table.items():
    if pid.lower().startswith("boss_") or pid == "RowName": continue
    j, n = cases((r.get("dayTimeLocations") or {}).get("Locations")), cases((r.get("nightTimeLocations") or {}).get("Locations"))
    if not j and not n: continue
    zones[pid] = [j] if j == n else [j, n]   # une seule chaîne quand le jour et la nuit sont pareils

# --- Repères : map_data_fr.js = suite de « var nom = <JSON>; », découpée puis lue comme du JSON.
src = lire("https://paldb.cc/js/map_data_fr.js", "map_data_fr.js")
morceaux = re.split(r"(?:^|;)\s*var\s+([A-Za-z_]+)\s*=\s*", src)
donnees = {nom: json.loads(v.strip().rstrip(";")) for nom, v in zip(morceaux[1::2], morceaux[2::2])}
# type de paldb → [couche, nom affiché par défaut]
COUCHES = {
    "Dungeon": "donjon", "Alpha Pal": "alpha", "Tower": "tour", "Fast Travel": "voyage", "Enemy Camp": "camp",
    "Bounty": "recherche", "Wandering Merchant": "marchand", "Pal Merchant": "marchand", "Black Marketeer": "marchand",
    "Lifmunk Effigy": "statue", "Treasure Map": "tresor",
    "Ore": "minerai", "Coal": "charbon", "Sulfur": "soufre", "Pure Quartz": "quartz", "Chromite": "chromite", "Hexolite Quartz": "hexoquartz",
}
NOMS = {"Wandering Merchant": "Colporteur", "Pal Merchant": "Marchand de pals", "Black Marketeer": "Contrebandier",
        "Lifmunk Effigy": "Statue de Lifmunk", "Treasure Map": "Carte au trésor", "Enemy Camp": "Camp ennemi"}
reperes = {c: [] for c in dict.fromkeys(COUCHES.values())}
vus = set()
for x in donnees["fixedDungeon"]:
    c = COUCHES.get(x.get("type"))
    pos = x.get("pos")
    f = c and pos and fraction(pos["X"], pos["Y"])
    if not f: continue
    g, h = int(f[0] * 4096), int(f[1] * 4096)
    if (c, g, h) in vus: continue
    vus.add((c, g, h))
    nom = texte(x.get("item")) or NOMS.get(x["type"], "")
    if x["type"] in NOMS and x["type"] not in ("Treasure Map", "Enemy Camp"): nom = NOMS[x["type"]]
    r = [g, h]
    if c == "minerai" or c in ("charbon", "soufre", "quartz", "chromite", "hexoquartz", "statue", "tresor"):
        reperes[c].append(r); continue   # tous pareils : la position suffit
    r.append(nom)
    r.append(x.get("lv") or 0)
    if c == "alpha": r.append(re.sub(r"(?i)^boss_", "", x.get("id") or ""))
    if c == "marchand": r.append({"Wandering Merchant": "SalesPerson", "Pal Merchant": "PalDealer", "Black Marketeer": "Male_DarkTrader01"}[x["type"]])
    reperes[c].append(r)

json.dump({"source": "paldb.cc (DT_PaldexDistributionData, map_data_fr.js)", "date": time.strftime("%Y-%m-%d"),
           "zones": zones, "reperes": reperes}, open(SORTIE, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
print(len(zones), "pals", {c: len(l) for c, l in reperes.items()}, os.path.getsize(SORTIE), "octets")
