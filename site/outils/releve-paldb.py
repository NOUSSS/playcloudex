#!/usr/bin/env python3
# Relevé des données de Palworld pour l'Utilitaire du site (pals, élevage, objets et recettes), en
# français, d'après les pages publiques de paldb.cc (robots.txt : tout permis). Les pages lues sont
# gardées dans un cache (--cache, par défaut /tmp/paldb/cache) : relancer après une mise à jour du
# jeu avec --frais pour tout relire. Sortie : site/utilitaire-palworld.json (JSON compact).
#   python3 site/outils/releve-paldb.py [--frais] [--cache DOSSIER]
import concurrent.futures, html, json, os, re, sys, time, urllib.parse, urllib.request

RACINE = "https://paldb.cc/fr/"
UA = "Mozilla/5.0 (X11; Linux x86_64) cloudex-utilitaire (releve occasionnel)"
args = sys.argv[1:]
CACHE = args[args.index("--cache") + 1] if "--cache" in args else "/tmp/paldb/cache"
FRAIS = "--frais" in args
SORTIE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "utilitaire-palworld.json")
os.makedirs(CACHE, exist_ok=True)

def page(nom):
    f = os.path.join(CACHE, re.sub(r"[^A-Za-z0-9_.-]", "_", nom) + ".html")
    if not FRAIS and os.path.exists(f):
        return open(f, encoding="utf-8").read()
    for essai in range(4):
        try:
            req = urllib.request.Request(RACINE + urllib.parse.quote(nom, safe="_%-().'"), headers={"User-Agent": UA})
            t = urllib.request.urlopen(req, timeout=40).read().decode("utf-8")
            open(f, "w", encoding="utf-8").write(t)
            time.sleep(0.4)
            return t
        except Exception as e:
            if getattr(e, "code", 0) == 404: return ""
            time.sleep(3 * (essai + 1))
    print("échec", nom, file=sys.stderr)
    return ""

def tout(noms, n=3):
    with concurrent.futures.ThreadPoolExecutor(n) as ex:
        return dict(zip(noms, ex.map(page, noms)))

texte = lambda s: re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", s))).strip()
icone = lambda s: (re.search(r"T_itemicon_([A-Za-z0-9_]+)\.webp", s) or re.search(r"/([A-Za-z0-9_]+)\.webp", s) or [None, None])[1]

def section(s, titre, fin="card mt-3"):
    i = s.find(titre)
    if i < 0: return ""
    j = s.find(fin, i)
    return s[i: j if j > 0 else i + 20000]

def valeurs(s):
    # Blocs « clé / valeur » des cartes Stats, Movement et Others.
    r = {}
    for b in re.findall(r'<div class="d-flex justify-content-between p-2 align-items-center border-bottom">(.*?)</div>\s*</div>?', s, re.S):
        pass
    for m in re.finditer(r'border-bottom">\s*<div>(.*?)</div>(.*?)<div>([^<]*)</div>\s*</div>', s, re.S):
        r.setdefault(texte(m.group(1)), texte(m.group(3)))   # la 1re valeur : stats de base (pas celles du niveau 80)
    return r

# ---------- pals
liste = page("Pals")
pals_ids = []
noms_pals = {}
for m in re.finditer(r'<a data-pal-id="([^"]+)" class="itemname"[^>]*href="([^"]+)">(.*?)</a>', liste, re.S):
    if m.group(2) not in [p[1] for p in pals_ids]: pals_ids.append((m.group(1), m.group(2))); noms_pals[m.group(1)] = texte(m.group(3))
print(len(pals_ids), "pals", file=sys.stderr)
pages_pals = tout([h for _, h in pals_ids])
pals = {}
for pid, href in pals_ids:
    s = pages_pals[href]
    if not s: continue
    v = valeurs(s)
    nom = noms_pals.get(pid) or href
    travail = sorted({(int(a), int(b)) for a, b in re.findall(r'T_icon_palwork_(\d\d)\.webp.{0,200}?Lv</span>\s*(?:<span[^>]*>)?(\d+)', s, re.S)})
    drops = []
    for tr in re.findall(r"<tr>(.*?)</tr>", section(s, "Possible Drops", "</table>"), re.S):
        a = re.search(r'href="([^"]+)"', tr)
        tds = [texte(x) for x in re.findall(r"<td[^>]*>(.*?)(?=<td|$)", tr, re.S)]
        if not a or len(tds) < 3: continue
        d = [a.group(1), tds[1], tds[-1]] + ([int(tds[2])] if len(tds) >= 4 and tds[2].isdigit() else [])   # niveau du pal minimum
        if d not in drops: drops.append(d)
    pn = re.search(r'Partner Skill</span>:\s*([^<]+)</h5>(.*?)<div class="flex-grow-1">(.*?)</div>', s, re.S)
    pdesc = re.sub(r"\s*Technologies \d+$", "", (texte(pn.group(1)) + " : " + texte(pn.group(3)))) if pn else ""
    pals[pid] = {
        "nom": nom, "lien": href, "n": v.get("ZukanIndex", ""), "suffixe": v.get("ZukanIndexSuffix", ""),
        "elts": [v[k] for k in ("ElementType1", "ElementType2") if v.get(k) and v[k] != "None"],
        "rarete": v.get("Rarity", ""), "pv": v.get("PV", ""), "att": v.get("Attaque", ""), "def": v.get("Défense", ""),
        "rang": int(v.get("CombiRank") or 0), "prio": int(v.get("CombiDuplicatePriority") or 0),
        "nourriture": v.get("FoodAmount", ""), "taille": v.get("Size", ""),
        "vitesse": [v.get("WalkSpeed", ""), v.get("RunSpeed", ""), v.get("RideSprintSpeed", "")],
        "travail": travail, "butin": drops[:12], "partenaire": pdesc[:600],
        "passifs": [texte(x) for x in re.findall(r'>([^<>]+)</div>\s*<img class="pe-2 py-1 passive_img_rank"', s)],
    }

# ---------- élevage
ferme = page("Breeding_Farm")
# Les titres « Breed Combi » et « Breed Unique » sont aussi dans le sommaire en haut : prendre les derniers.
def tableau(titre, fin):
    i = ferme.rfind(titre); j = ferme.find(fin, i + len(titre))
    return ferme[i: j if j > 0 else len(ferme)] if i >= 0 else ""
combi = set(re.findall(r'data-pal-id="([^"]+)"', tableau("Breed Combi /", "Breed Unique /")))
uniques = []
for tr in re.findall(r"<tr>(.*?)</tr>", tableau("Breed Unique /", "</table>"), re.S):
    ids = re.findall(r'data-pal-id="([^"]+)"', tr)
    if len(ids) == 3: uniques.append(ids)

# ---------- comment obtenir un objet (sections de sa page)
def carte_section(s, titre):
    """Lignes du tableau d'une carte « titre » de la page (pas les menus, qui ont les mêmes mots)."""
    m = re.search(r'card-title[^>]*>\s*' + re.escape(titre), s)
    if not m: return []
    j = s.find("card-title", m.end())
    bloc = s[m.start(): j if j > 0 else m.start() + 30000].split("<tbody>", 1)
    return bloc[1].split("<tr>")[1:] if len(bloc) > 1 else []
COFFRES = [("Ancient Relic", "Reliques antiques"), ("TreasureMap", "Cartes au trésor"), ("Oilrig", "Plateformes pétrolières"),
           ("Ancient Ruin", "Ruines antiques"), ("Fishing", "Pêche"), ("EnemyCamp", "Camps ennemis"), ("Expedition", "Expéditions"),
           ("Salvage", "Repêchage à l'aimant"), ("Supply", "Ravitaillements"), ("Fruits_", "Arbres fruitiers"), ("Ferme", "À la ferme (Vixy, Vaelet)"),
           ("_NPC", "Habitants"), ("Yakushima", "Île Yakushima"), ("Junk", "Épaves"), ("WorldTree", "Arbre-Monde"), ("", "Coffres de l'île")]
def categorie_coffre(nom):
    return next(c for k, c in COFFRES if k in nom) if nom else ""
def categorie_boutique(nom):
    if not nom: return ""
    for k, c in (("Caravan", "Colporteur"), ("Wander", "Colporteur"), ("Vagrant", "Colporteur"), ("Arena", "Arène"),
                 ("Dungeon", "Boutique des donjons"), ("Medal", "Marchand de médailles"), ("Bounty", "Boutique des recherchés")):
        if k in nom: return c
    return "Marchand (" + nom + ")" if not re.search(r"[_0-9]", nom) else "Marchand"

# ---------- objets
items = page("Items")
objets_liens, fiches = [], {}
for m in re.finditer(r'<a data-hover="[^"]*" href="([^"]+)"><img[^>]*src="[^"]*/([A-Za-z0-9_]+)\.webp"[^>]*bg_rarity(\d)[^>]*/></a></div><div class="flex-grow-1 mx-2"><a class="itemname"[^>]*>(.*?)</a><div>(.*?)</div>', items, re.S):
    if m.group(1) in fiches: continue
    objets_liens.append(m.group(1))
    fiches[m.group(1)] = {"nom": texte(m.group(4)), "ic": m.group(2).replace("T_itemicon_", ""), "rarete": int(m.group(3)), "desc": texte(m.group(5))[:300]}
print(len(objets_liens), "objets", file=sys.stderr)
pages_objets = tout(objets_liens)
objets = {}
for href in objets_liens:
    s = pages_objets[href]
    if not s: continue
    o = dict(fiches[href])
    t = re.search(r"<div>Type</div>\s*<div>(.*?)</div>", s, re.S)
    if t: o["type"] = texte(t.group(1))
    bloc = section(s, ">Materials<", "</table>")
    if bloc:
        prod = section(s, "Production", ">Materials<")
        # « fr_Text » = atelier pas encore traduit sur paldb (pas en jeu) : on l'écarte.
        ats = [(texte(n), ic) for ic, n in re.findall(r'T_icon_buildObject_([A-Za-z0-9_]+)\.webp"[^>]*class="size32"/>([^<]+)</a>', prod) if not n.startswith("fr_")][:6]
        o["ateliers"] = [n for n, _ in ats]
        o["atIc"] = [ic for _, ic in ats]   # icônes des ateliers (T_icon_buildObject_…)
        rang = re.search(r"<tbody>\s*<tr>(.*?)</tr>|<tbody>(.*?)(?:<tr>|$)", bloc, re.S)
        lignes = re.split(r"<tr>", bloc.split("<tbody>", 1)[-1])
        # La table liste aussi les recettes qui UTILISENT l'objet : garder la ligne dont le produit est l'objet.
        premiere = next((l for l in lignes if len(l.split("<td>")) > 2 and re.search(r'href="' + re.escape(href) + '"', l.split("<td>")[2])), "")
        cellules = premiere.split("<td>")
        mat = cellules[1] if len(cellules) > 1 else ""
        o["materiaux"] = [[a, int(q)] for a, q in re.findall(r'href="([^"]+)">.*?<small class="itemQuantity">(\d+)</small>', mat, re.S)]
        q = re.search(r'<small class="itemQuantity">(\d+)</small>', cellules[2] if len(cellules) > 2 else "")
        o["fait"] = int(q.group(1)) if q else 1
        t = re.search(r"Technologies Lv\. (\d+)", premiere)
        if t: o["tech"] = int(t.group(1))
    if not o.get("materiaux"): o.pop("materiaux", None); o.pop("ateliers", None); o.pop("atIc", None); o.pop("fait", None); o.pop("tech", None)
    # Description du jeu sans la phrase « Fabrication possible à : … » (la fiche le dit déjà).
    o["desc"] = re.sub(r"\s*Fabrication possible à\s*:.*$", "", o.get("desc", "")).strip()
    # Comment l'obtenir : pals qui le lâchent (Alpha, tours, raids compris), coffres, marchands, carte.
    ob = {}
    pals_d, raids = [], []
    for row in carte_section(s, "Dropped By"):
        pid = re.search(r'data-pal-id="([^"]+)"', row)
        if not pid: continue
        nom = texte(re.search(r'</?img[^>]*/>([^<]*)</a>', row).group(1)) if re.search(r'</?img[^>]*/>([^<]*)</a>', row) else ""
        if pid.group(1).startswith("RAID_") or "(Raid)" in row:
            base = re.sub(r"\s*\(ultra\)|^\[Master\]\s*", "", nom)
            if base and base not in raids: raids.append(base)
        else:
            pid2 = re.sub(r"(?i)^boss_", "", pid.group(1))
            quand = "tour" if "Tower" in row else "alpha" if ("First Defeat" in row or pid.group(1).lower().startswith("boss_")) else ""
            if [pid2, quand] not in pals_d: pals_d.append([pid2, quand])
    if pals_d: ob["pals"] = pals_d[:30]
    if raids: ob["raids"] = raids[:8]
    coffres = []
    for row in carte_section(s, "Treasure Box"):
        c = categorie_coffre(texte(row.split("<td")[1] if "<td" in row else row))
        if c and c not in coffres: coffres.append(c)
    if coffres: ob["coffres"] = coffres
    boutiques = []
    for row in carte_section(s, "Wandering Merchant"):
        cel = row.split("<td")
        b = categorie_boutique(texte("<x" + cel[2]) if len(cel) > 2 else "")
        if b and b not in boutiques: boutiques.append(b)
    if boutiques: ob["marchands"] = boutiques
    carte = re.search(r'Palpagos_Islands\?filters=([A-Za-z ]+)"', s)
    if carte: ob["carte"] = carte.group(1)
    if ob: o["obtenir"] = ob
    objets[href] = o

# Pals des sources : seulement ceux de la liste (la casse varie chez paldb, et les pals de quête n'y sont pas).
par_min = {k.lower(): k for k in pals}
for o in objets.values():
    ob = o.get("obtenir")
    if not ob or "pals" not in ob: continue
    vus, l = set(), []
    for pid, quand in ob["pals"]:
        k = par_min.get(pid.lower())
        if k and (k, quand) not in vus: vus.add((k, quand)); l.append([k, quand] if quand else [k])
    if l: ob["pals"] = l
    else: del ob["pals"]
    if not ob: del o["obtenir"]

json.dump({"source": "paldb.cc", "version": (re.search(r"Version\s*</[^>]+>\s*<[^>]+>\s*(v[0-9.]+)", liste) or re.search(r"(v1\.\d+\.\d+)", liste)).group(1),
           "date": time.strftime("%Y-%m-%d"), "pals": pals, "combi": sorted(combi), "uniques": uniques, "objets": objets},
          open(SORTIE, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
print("écrit", SORTIE, os.path.getsize(SORTIE), file=sys.stderr)
