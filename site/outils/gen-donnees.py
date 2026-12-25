#!/usr/bin/env python3
# Noms français de Palworld (objets, attaques, passifs), statistiques et aptitudes des espèces, d'après paldb.cc
# (robots.txt : tout permis). Après une mise à jour du jeu : relancer avec --frais (une vingtaine de minutes).
# Sortie : app/src/worker/palworld-donnees.js. Ce qu'elle connaît est relu et jamais perdu ; un nouvel objet ou une
# nouvelle attaque se trouve par les listes de paldb. Un nouveau passif y est sans son id : la fin les nomme.
#   python3 site/outils/gen-donnees.py [--frais] [--cache DOSSIER]
import concurrent.futures, hashlib, html, json, os, re, shutil, sys, time, urllib.parse, urllib.request

args = sys.argv[1:]
dossier = args[args.index("--cache") + 1] if "--cache" in args else "/tmp/paldb/donnees"
sortie = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "app", "src", "worker", "palworld-donnees.js")
if "--frais" in args: shutil.rmtree(dossier, ignore_errors=True)
os.makedirs(dossier, exist_ok=True)
propre = lambda t: re.sub(r"\s+", " ", html.unescape(re.sub(r"<[^>]+>", " ", t))).strip()

# Une page absente rend "" ; toute autre erreur arrête, plutôt que d'écrire des données à trous.
def page(chemin):
    f = os.path.join(dossier, hashlib.sha1(chemin.encode()).hexdigest())
    if os.path.exists(f):
        with open(f, encoding="utf-8") as g: return g.read()
    for essai in range(4):
        try:
            req = urllib.request.Request("https://paldb.cc/" + chemin, headers={"User-Agent": "Mozilla/5.0 (X11; Linux x86_64) cloudex-utilitaire (releve occasionnel)"})
            t = urllib.request.urlopen(req, timeout=60).read().decode("utf-8")
            break
        except OSError as e:
            if getattr(e, "code", 0) == 404: t = ""; break
            if essai == 3: raise
            time.sleep(3 * (essai + 1))
    with open(f, "w", encoding="utf-8") as g: g.write(t)
    time.sleep(0.4)
    return t

def pages(chemins):
    with concurrent.futures.ThreadPoolExecutor(3) as ex:
        return list(ex.map(page, chemins))
def bulles(prefixe, ids):
    return dict(zip(ids, pages(["fr/hover?s=" + urllib.parse.quote(prefixe + i, safe="") for i in ids])))

with open(sortie, encoding="utf-8") as g: avant = g.read()
deja = lambda nom: json.loads(re.search(r"^export const " + nom + r" = (.*);$", avant, re.M).group(1))
nom_de = lambda s: "" if s.strip() == "fr_Text" else html.unescape(s).strip()   # « fr_Text » : pas encore traduit

# Les listes ne donnent que l'adresse de chaque page ; les ids se lisent dessus (« Code »), un par variante de l'objet.
def nouveaux(liste, motif, connus):
    liens = sorted(set(re.findall(motif, page("fr/" + liste))))
    codes = {c for t in pages(["fr/" + l for l in liens]) for c in re.findall(r"<div>Code</div>\s*<div>([A-Za-z0-9_]+)</div>", t)}
    return sorted(codes - set(connus))

# ---- objets : id -> [nom, icône, rareté]. L'icône est notée sans « T_itemicon_ », ou « +x » pour « T_icon_item_x ».
objets = deja("OBJETS")
textes = bulles("Items/", sorted(objets))
textes.update(bulles("Items/", nouveaux("Items", r'<a class="itemname"[^>]* href="([^"]+)"', textes)))
for oid, t in textes.items():
    t = t.split('class="card-body')[0]   # la suite montre d'autres objets (recette)
    texture = r"InventoryItemIcon/Texture/T_(itemicon|icon_item)_([A-Za-z0-9_]+)\.webp"
    icone = re.search(r"background-image: url\([^)]*" + texture, t) or re.search(texture, t)   # un plan : son papier, pas l'objet dessiné dessus
    nom = re.search(r'class="itemname"[^>]*>([^<]+)<', t)
    rar = re.search(r"banner_rarity(\d)", t)
    if icone and nom:
        objets[oid] = [nom_de(nom.group(1)), ("+" if icone.group(1) == "icon_item" else "") + icone.group(2), int(rar.group(1)) if rar else 0]

# ---- attaques : id -> [nom, élément (0-8), puissance]
attaques = deja("ATTAQUES")
textes = bulles("Waza/EPalWazaID::", sorted(attaques))
textes.update(bulles("Waza/EPalWazaID::", nouveaux("Active_Skills", r'href="([^"]+)" class="element_color_', textes)))
for wid, t in textes.items():
    m = re.search(r'class="element_color_(\d+)">([^<]+)</a>', t)
    p = re.search(r"Puissance: <span[^>]*>(\d+)<", t)
    if m:
        attaques[wid] = [nom_de(m.group(2)), int(m.group(1)), int(p.group(1)) if p else 0]

# ---- passifs : id -> [nom, rang, effet]
passifs = deja("PASSIFS")
stats_passifs = json.loads(page("json/passives_fr.json"))
for pid, t in bulles("PassiveSkills/", sorted(set(passifs) | set(stats_passifs))).items():
    r = re.search(r"passive-rank(-?\d+)[^>]*>([^<]+)<", t)
    if not r:
        continue
    corps = re.search(r'<div class="p-2"[^>]*>(.*)', t, re.S)
    effet = propre(corps.group(1)) if corps else ""
    effet = re.sub(r"<[^>]*>", "", effet)
    passifs[pid] = [html.unescape(r.group(2)).strip(), min(int(r.group(1)), 5), effet[:260]]   # le site dessine jusqu'au rang 5
# effets chiffrés (attaque, défense, travail) des passifs, pour les statistiques
effets = {k: [v.get("ShotAttack", 0), v.get("Defense", 0), v.get("CraftSpeed", 0), 0] for k, v in stats_passifs.items()}
# Les autres (Arbre-Monde, mutations…) : d'après le texte de l'effet, seulement ce qui touche le pal
# lui-même (« Attaque + 40 % », « Défense -30 % », « PV max -50 % ») ; « l'attaque du joueur » n'en est pas.
def chiffre(motif, t):
    m = re.search(motif + r"\s*([+-])\s*(\d+)\s*%", t)
    return (int(m.group(2)) * (-1 if m.group(1) == "-" else 1)) if m else 0
for k, (nom, rang, effet) in passifs.items():
    if k in effets:
        continue
    e = [chiffre(r"(?<![’'])\bAttaque", effet), chiffre(r"\bDéfense", effet), chiffre(r"\bVitesse de travail", effet), chiffre(r"\bPV(?: max)?", effet)]
    if any(e):
        effets[k] = e

# ---- espèces : code -> [pv, attaque, défense, confiance pv, att, déf] (+ boss) et aptitudes au travail
especes = {}
for p in json.loads(page("json/iv_fr.json")):
    e = [p["Hp"], p["ShotAttack"], p["Defense"], p.get("Friendship_Hp", 0), p.get("Friendship_ShotAttack", 0), p.get("Friendship_Defense", 0)]
    b = p.get("Boss")
    if b:
        e.append([b["Hp"], b["ShotAttack"], b["Defense"], b.get("Friendship_Hp", 0), b.get("Friendship_ShotAttack", 0), b.get("Friendship_Defense", 0)])
    especes[p["Code"]] = e
travail = {}
pals = page("fr/Pals")
for m in re.finditer(r'<a data-pal-id="([A-Za-z0-9_]+)" class="itemname"', pals):
    bloc = pals[m.end():m.end() + 3000]
    fin = bloc.find('<input type="checkbox"')
    t = [(int(a), int(b)) for a, b in re.findall(r"T_icon_palwork_(\d+)\.webp\"[^>]*/>(\d+)</button>", bloc[:fin if fin > 0 else 3000])]
    if t:
        travail[m.group(1)] = "".join("%02d%d" % x for x in t)

entete = """// Données de Palworld en français, générées par gen-donnees.py d'après les pages
// publiques de paldb.cc (https://paldb.cc/fr/Items, Active_Skills, Passive_Skills, Pals, json/iv_fr.json,
// json/passives_fr.json et les infobulles hover?s=…). Ne pas éditer à la main : relancer le script.
// OBJETS : id -> [nom, icône (T_itemicon_<icône> chez paldb, « +x » pour T_icon_item_x), rareté 0-4]
// ATTAQUES : id (sans « EPalWazaID:: ») -> [nom, élément (0 neutre, 1 feu, 2 eau, 3 électrique, 4 plante,
//   5 ténèbres, 6 dragon, 7 terre, 8 glace), puissance]
// PASSIFS : id -> [nom, rang (-3 à 5), effet]  ;  EFFETS : id -> [attaque %, défense %, travail %, PV %]
// ESPECES : code -> [pv, attaque, défense, confiance pv, attaque, défense, [mêmes valeurs en alpha]]
// TRAVAIL : code -> aptitudes « TTN » à la suite (T : n° d'icône paldb T_icon_palwork_TT, N : niveau)
"""
with open(sortie, "w", encoding="utf-8", newline="\n") as f:
    f.write(entete)
    for nom, v in (("OBJETS", objets), ("ATTAQUES", attaques), ("PASSIFS", passifs), ("EFFETS", effets), ("ESPECES", especes), ("TRAVAIL", travail)):
        f.write("export const %s = %s;\n" % (nom, json.dumps(v, ensure_ascii=False, separators=(",", ":"), sort_keys=True)))
print("objets", len(objets), "attaques", len(attaques), "passifs", len(passifs), "especes", len(especes), "travail", len(travail))
passifs_de_pal = page("fr/Passive_Skills").split('class="tab-pane')[1]   # les autres onglets : passifs d'équipement et du joueur
connus = {v[0] for v in passifs.values()}
print("passifs sans id connu :", sorted({n for n in map(nom_de, re.findall(r'class="passive-rank[^>]*>([^<]+)<', passifs_de_pal)) if n and n not in connus}))
