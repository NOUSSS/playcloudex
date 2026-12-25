#!/usr/bin/env python3
# Relevé des objets de Minecraft pour la recherche de l'Utilitaire : nom français, icône, recettes et comment
# les obtenir. Tout vient des fichiers du jeu chez Mojang, gardés dans --cache (par défaut /tmp/mc-releve).
# Après une mise à jour du jeu : changer VERSION et relancer. Sortie : site/utilitaire-minecraft.json.
#   python3 site/outils/releve-minecraft.py [--cache DOSSIER]
import glob, json, os, sys, urllib.request, zipfile

VERSION = "26.3"
args = sys.argv[1:]
CACHE = args[args.index("--cache") + 1] if "--cache" in args else "/tmp/mc-releve"
SORTIE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "utilitaire-minecraft.json")
os.makedirs(CACHE, exist_ok=True)

def telecharger(url, nom):
    f = os.path.join(CACHE, nom)
    if not os.path.exists(f):
        with urllib.request.urlopen(url, timeout=120) as r, open(f + ".part", "wb") as o:
            o.write(r.read())
        os.replace(f + ".part", f)
    return f

manifeste = json.load(open(telecharger("https://piston-meta.mojang.com/mc/game/version_manifest_v2.json", "manifeste.json")))
v = next(x for x in manifeste["versions"] if x["id"] == VERSION)
info = json.load(open(telecharger(v["url"], VERSION + ".json")))
jar = zipfile.ZipFile(telecharger(info["downloads"]["client"]["url"], VERSION + "-client.jar"))
index = json.load(open(telecharger(info["assetIndex"]["url"], VERSION + "-index.json")))
h = index["objects"]["minecraft/lang/fr_fr.json"]["hash"]
FR = json.load(open(telecharger("https://resources.download.minecraft.net/" + h[:2] + "/" + h, VERSION + "-fr_fr.json"), encoding="utf-8"))
lire = lambda chemin: json.loads(jar.read(chemin))
EN = lire("assets/minecraft/lang/en_us.json")
fichiers = jar.namelist()
dans = lambda prefixe: sorted(f for f in fichiers if f.startswith(prefixe) and f.endswith(".json"))
court = lambda i: i.split(":", 1)[-1]

# ---------- objets : nom et icône (texture plate de l'objet, sinon rendu 3D du wiki par son nom anglais)
def modele(m):
    # Premier modèle d'une définition d'objet (les sélecteurs prennent le cas par défaut, sinon le premier).
    if not isinstance(m, dict): return None
    if m.get("type") in ("minecraft:model", "model"): return m.get("model")
    for k in ("fallback", "on_false", "model"):
        r = modele(m.get(k))
        if r: return r
    for k in ("cases", "entries", "models"):
        for c in m.get(k) or []:
            r = modele(c.get("model") if "model" in c and isinstance(c.get("model"), dict) and "type" in c["model"] else c)
            if r: return r
    return None

def texture(nom_modele, profondeur=0):
    chemin = "assets/minecraft/models/" + court(nom_modele) + ".json"
    if profondeur > 6 or chemin not in fichiers: return None
    m = lire(chemin)
    t = (m.get("textures") or {}).get("layer0")
    if t and court(m.get("parent", "item/generated")).startswith("item/"): return court(t)
    p = m.get("parent")
    if p and court(p).startswith("item/") and court(p) not in ("item/generated", "item/handheld"): return texture(p, profondeur + 1)
    return None

def texture_bloc(nom_modele, profondeur=0):
    # Texture de repli d'un bloc (si le wiki n'a pas son rendu) : face « all », « side », « texture »… de son modèle.
    chemin = "assets/minecraft/models/" + court(nom_modele) + ".json"
    if profondeur > 6 or chemin not in fichiers: return None
    m = lire(chemin); t = m.get("textures") or {}
    for k in ("all", "side", "texture", "front", "top", "end", "cross", "plant", "pattern", "particle"):
        if isinstance(t.get(k), str) and not t[k].startswith("#"): return court(t[k])
    return texture_bloc(m["parent"], profondeur + 1) if m.get("parent") else None

O = {}
for f in dans("assets/minecraft/items/"):
    id_ = f.rsplit("/", 1)[1][:-5]
    nom = FR.get("item.minecraft." + id_) or FR.get("block.minecraft." + id_)
    if not nom or id_ in ("air",): continue
    m = modele(lire(f).get("model"))
    t = texture(m) if m and court(m).startswith("item/") else None
    o = {"n": nom}
    if t: o["t"] = t
    else:
        # Le cuivre ciré a le même rendu que l'autre, et le wiki ne le donne pas.
        nu = id_[6:] if id_.startswith("waxed_") else id_
        o["w"] = (EN.get("block.minecraft." + nu) or EN.get("item.minecraft." + nu) or nu).replace(" ", "_")
        b = texture_bloc(m) if m else None
        if b and b != "block/" + id_: o["b"] = b
    # Nom anglais pour la recherche (« e »), omis quand le nom du wiki le donne déjà.
    en = EN.get("item.minecraft." + id_) or EN.get("block.minecraft." + id_)
    if en and en.replace(" ", "_") != o.get("w"): o["e"] = en
    O[id_] = o

# ---------- étiquettes d'objets (#minecraft:planks…), déroulées
ETIQ_BRUTES = {f[len("data/minecraft/tags/item/"):-5]: lire(f)["values"] for f in dans("data/minecraft/tags/item/")}
def derouler(nom, vu=()):
    r = []
    for x in ETIQ_BRUTES.get(nom, []):
        x = x["id"] if isinstance(x, dict) else x
        if x.startswith("#"):
            if court(x[1:]) not in vu: r += derouler(court(x[1:]), vu + (nom,))
        elif court(x) in O and court(x) not in r: r.append(court(x))
    return r
ETIQ = {}
def ingredient(x):
    # Un ingrédient : « id », « #étiquette » ou liste d'ids ; rendu en liste d'ids ou « #étiquette » (gardée à part).
    if isinstance(x, dict): x = x.get("item") or ("#" + x["tag"] if "tag" in x else None)
    if isinstance(x, list):
        l = [court(i) for i in x if court(i) in O]
        return l[0] if len(l) == 1 else l
    if not x: return None
    if x.startswith("#"):
        e = court(x[1:])
        if e not in ETIQ: ETIQ[e] = derouler(e)
        return "#" + e
    return court(x)

# ---------- recettes, par objet obtenu
R = {}
SORTES = {"minecraft:smelting": "four", "minecraft:blasting": "haut", "minecraft:smoking": "fumoir", "minecraft:campfire_cooking": "camp", "minecraft:stonecutting": "taille"}
for f in dans("data/minecraft/recipe/"):
    r = lire(f); ty = r["type"]; res = r.get("result") or {}
    cible = court(res.get("id", "")) if isinstance(res, dict) else court(res)
    if cible not in O: continue
    n = int(res.get("count", 1)) if isinstance(res, dict) else 1
    e = None
    if ty == "minecraft:crafting_shaped":
        cles = {k: ingredient(x) for k, x in r["key"].items()}
        lignes = r["pattern"]
        e = {"s": "etabli", "g": [[cles.get(c) for c in l] for l in lignes]}
    elif ty == "minecraft:crafting_shapeless":
        e = {"s": "etabli", "l": [ingredient(x) for x in r["ingredients"]]}
    elif ty == "minecraft:crafting_transmute":
        e = {"s": "etabli", "l": [ingredient(r["input"]), ingredient(r["material"])]}
    elif ty in SORTES:
        e = {"s": SORTES[ty], "i": ingredient(r["ingredient"])}
        if r.get("experience"): e["xp"] = r["experience"]
    elif ty == "minecraft:smithing_transform":
        e = {"s": "forge", "l": [ingredient(r["template"]), ingredient(r["base"]), ingredient(r["addition"])]}
    if not e: continue
    if n > 1: e["n"] = n
    # Les recettes qui reteignent un objet déjà fait passent après la vraie recette ; défaire ou refaire un
    # bloc, après la vraie façon ; le minerai cuit (Toucher de soie), après le minerai brut.
    ings = [json.dumps(x) for x in (e.get("l") or sum(e.get("g") or [], []) or [e.get("i")]) if x]
    neuf = (len(ings) == 1 and n == 9) or (len(ings) == 9 and len(set(ings)) == 1)
    e["_ordre"] = (1 if f.rsplit("/", 1)[1].startswith("dye_") or "_dye" in (r.get("group") or "") else 0, neuf,
                   "_ore" in json.dumps(e.get("i", "")), ["etabli", "four", "haut", "fumoir", "camp", "taille", "forge"].index(e["s"]))
    if (len(ings) == 1 and n == 9) or "_ore" in json.dumps(e.get("i", "")): e["x"] = 1   # façon secondaire : la fiche montre d'abord comment l'obtenir
    R.setdefault(cible, []).append(e)
for l in R.values():
    l.sort(key=lambda e: e.pop("_ordre"))
    # Même recette au four et au haut-fourneau (ou au fumoir, au feu de camp) : une seule fiche, plusieurs postes.
    vus = {}
    for e in list(l):
        if e["s"] in ("four", "haut", "fumoir", "camp"):
            cle = json.dumps(e["i"])
            if cle in vus: vus[cle].setdefault("aussi", []).append(e["s"]); l.remove(e)
            else: vus[cle] = e

# ---------- comment l'obtenir : tables de butin
STRUCTURES = {
    "abandoned_mineshaft": "Puits de mine abandonné", "ancient_city": "Cité antique", "ancient_city_ice_box": "Cité antique (glacière)",
    "bastion_bridge": "Vestige de bastion (pont)", "bastion_hoglin_stable": "Vestige de bastion (écurie à hoglins)",
    "bastion_other": "Vestige de bastion", "bastion_treasure": "Vestige de bastion (trésor)", "buried_treasure": "Trésor enfoui",
    "desert_pyramid": "Temple du désert", "end_city_treasure": "Cité de l'End", "igloo_chest": "Igloo", "jungle_temple": "Temple de la jungle",
    "jungle_temple_dispenser": "Temple de la jungle (piège)", "nether_bridge": "Forteresse du Nether", "pillager_outpost": "Avant-poste de pillards",
    "ruined_portal": "Portail en ruine", "shipwreck_map": "Épave (carte)", "shipwreck_supply": "Épave (provisions)",
    "shipwreck_treasure": "Épave (trésor)", "simple_dungeon": "Donjon", "spawn_bonus_chest": "Coffre bonus", "stronghold_corridor": "Fort (couloir)",
    "stronghold_crossing": "Fort (croisement)", "stronghold_library": "Fort (bibliothèque)", "underwater_ruin_big": "Ruines sous-marines",
    "underwater_ruin_small": "Ruines sous-marines", "woodland_mansion": "Manoir des bois", "village": "Village",
    "trial_chambers": "Chambre des épreuves", "abandoned_camp_common_chest": "Camp abandonné",
    "abandoned_camp_secret_chest": "Camp abandonné (coffre caché)", "abandoned_camp_barrel": "Camp abandonné (tonneau)",
}
GAMEPLAY = {
    "gameplay/fishing/fish": "Pêche (poisson)", "gameplay/fishing/junk": "Pêche (déchet)", "gameplay/fishing/treasure": "Pêche (trésor, avec Chance de la mer)",
    "gameplay/piglin_bartering": "Troc avec les piglins (lingot d'or)", "gameplay/cat_morning_gift": "Cadeau d'un chat au réveil",
    "gameplay/sniffer_digging": "Déterré par un renifleur", "gameplay/panda_sneeze": "Éternuement d'un bébé panda",
    "gameplay/chicken_lay": "Pondu par une poule", "gameplay/armadillo_shed": "Perdu par un tatou", "gameplay/turtle_grow": "Laissé par une tortue qui grandit",
    "gameplay/hero_of_the_village": "Cadeau des villageois (Héros du village)",
    "archaeology": "Pinceau sur du sable ou du gravier suspect", "brush/armadillo": "Pinceau sur un tatou", "shearing": "Cisailles",
    "charged_creeper": "Tué par un creeper chargé", "harvest/beehive": "Cisailles sur une ruche pleine", "harvest/cave_vine": "Récolte des lianes des cavernes",
    "harvest/sweet_berry_bush": "Récolte d'un buisson à baies", "carve/pumpkin": "Cisailles sur une citrouille", "pots/trial_chambers": "Pot décoré cassé (chambre des épreuves)",
    "spawners/trial_chamber": "Générateur d'épreuves", "spawners/ominous": "Générateur d'épreuves sinistre", "till/rooted_dirt": "Houe sur de la terre racineuse", "equipment": None, "dispensers": None, "pots": None,
}
def conditions(x):
    # Conditions d'une entrée ou d'un pool, à plat ; un nom (« tool/can_shear ») renvoie à data/minecraft/predicate.
    c = x.get("condition")
    if c is None: return []
    if isinstance(c, str): c = lire("data/minecraft/predicate/" + court(c) + ".json")
    if court(c["type"]) == "all_of": return [d for t in c["terms"] for d in conditions({"condition": t})]
    if court(c["type"]) == "any_of": return [{**c, "terms": [conditions({"condition": t}) for t in c["terms"]]}]
    return [c]
def chance_de(conds):
    p = 1.0
    for c in conds:
        if court(c["type"]) == "random_chance" and isinstance(c.get("chance"), (int, float)): p *= c["chance"]
    return p
def exige(conds):
    # Outil demandé, sans ce qu'une condition inversée exclut.
    t = json.dumps([c for c in conds if court(c["type"]) != "inverted"])
    return ({"soie"} if "silk_touch" in t else set()) | ({"cisailles"} if '"minecraft:shears"' in t or '"#minecraft:shears"' in t else set())
def tirages(t):
    if isinstance(t, (int, float)): return float(t)
    if isinstance(t, dict) and "min" in t: return (float(t["min"]) + float(t["max"])) / 2
    return 1.0

def objets_de(entree, notes, chance, pool_poids, r, profondeur=0):
    # Parcourt une entrée de table : ajoute à r[id] la meilleure chance trouvée et ses notes (toucher de soie, cisailles).
    ty = court(entree.get("type", ""))
    conds = conditions(entree)
    n = set(notes) | exige(conds)
    p = chance * (entree.get("weight", 1) / pool_poids if pool_poids else 1) * chance_de(conds)
    effets = json.dumps(entree.get("modifier", []))
    if ty == "item":
        i = court(entree["name"])
        # Un livre enchanté au hasard est écrit « livre » + enchant_randomly / enchant_with_levels.
        if i == "book" and "enchant_" in effets: i = "enchanted_book"
        if i in O:
            a = r.setdefault(i, [0, set()])
            a[0] = max(a[0], p); a[1] |= n
        # Un monstre mort en brûlant lâche la viande cuite (furnace_smelt) : la recette du four la donne.
        if "furnace_smelt" in effets:
            cuit = next((c for c, l in R.items() for e in l if e["s"] == "four" and e.get("i") == i), None)
            if cuit:
                a = r.setdefault(cuit, [0, set()]); a[0] = max(a[0], p); a[1] |= n | {"feu"}
    elif ty == "tag":
        for i in derouler(court(entree["items"][1:])):
            a = r.setdefault(i, [0, set()]); a[0] = max(a[0], p); a[1] |= n
    elif ty == "loot_table" and profondeur < 4:
        val = entree.get("value") or entree.get("name")
        t = lire("data/minecraft/loot_table/" + court(val) + ".json") if isinstance(val, str) and ("data/minecraft/loot_table/" + court(val) + ".json") in fichiers else val if isinstance(val, dict) else None
        if t:
            dedans = {}
            table(t, dedans, n, profondeur + 1)
            for i, (q, m) in dedans.items():
                a = r.setdefault(i, [0, set()]); a[0] = max(a[0], p * q); a[1] |= m
    for c in entree.get("children", []):
        objets_de(c, n, p, 0, r, profondeur)

def table(t, r, notes=frozenset(), profondeur=0):
    # Chance d'avoir au moins une fois chaque objet. Présent plusieurs fois dans un pool, ses poids s'additionnent.
    for pool in t.get("pools", []):
        conds = conditions(pool)
        n = set(notes) | exige(conds)
        entrees = pool.get("entries", [])
        poids = sum(e.get("weight", 1) for e in entrees)
        tirage = {}
        for e in entrees:
            une = {}
            objets_de(e, n, 1.0, poids, une, profondeur)
            for i, (p, m) in une.items():
                a = tirage.setdefault(i, [0, set()]); a[0] += p; a[1] |= m
        k = tirages(pool.get("rolls", 1))
        for i, (p, m) in tirage.items():
            p = chance_de(conds) * (1 - (1 - min(p, 1)) ** k)
            a = r.setdefault(i, [0, set()]); a[0] = 1 - (1 - a[0]) * (1 - p); a[1] |= m

S = {}  # objet -> liste de sources [sorte, quoi, chance?, notes?]
def ajouter(i, src):
    l = S.setdefault(i, [])
    if src not in l: l.append(src)

# Les tables appelées par une autre (récompenses rares des coffres-forts…) comptent par celle qui les appelle.
SOUS_TABLES = set()
def _sous(x):
    if isinstance(x, dict):
        if court(x.get("type", "")) == "loot_table" and isinstance(x.get("value"), str): SOUS_TABLES.add(court(x["value"]))
        for v in x.values(): _sous(v)
    elif isinstance(x, list):
        for v in x: _sous(v)
for f in dans("data/minecraft/loot_table/"): _sous(lire(f))
for f in dans("data/minecraft/loot_table/"):
    nom = f[len("data/minecraft/loot_table/"):-5]
    if nom in SOUS_TABLES: continue
    sorte = nom.split("/")[0]
    r = {}
    table(lire(f), r)
    for i, (p, n) in r.items():
        notes = sorted(n)
        if sorte == "blocks":
            b = nom.split("/", 1)[1]
            if b.startswith("potted_"): continue
            if b == i and not notes: src = ["bloc", b]
            else: src = ["casse", b]
        elif sorte == "entities":
            m = nom.split("/")[1]
            src = ["monstre", m]
        elif sorte in ("chests", "barrels"):
            parties = nom.split("/")[1:]
            cle = parties[0] if parties[0] in STRUCTURES else parties[-1]
            if cle not in STRUCTURES: sys.exit("lieu sans nom français : " + nom + ". L'ajouter à STRUCTURES.")
            lieu = STRUCTURES[cle]
            # Les récompenses de la chambre des épreuves sortent des coffres-forts (clé), pas des coffres.
            if cle == "trial_chambers" and parties[-1].startswith("reward"):
                lieu = "Coffre-fort sinistre (chambre des épreuves)" if "ominous" in parties[-1] else "Coffre-fort (chambre des épreuves)"
            src = ["coffre", lieu, round(min(p, 1) * 100)]
        else:
            lib = next((GAMEPLAY[k] for k in sorted(GAMEPLAY, key=len, reverse=True) if nom.startswith(k)), "")
            if not lib: continue
            src = ["autre", lib]
            if sorte == "shearing": src = ["autre", "Cisailles sur " + (FR.get("entity.minecraft." + nom.split("/")[1]) or nom.split("/")[1]).lower()]
        if notes and src[0] != "coffre": src.append(notes)
        ajouter(i, src)

# Ce que les tables de butin ne disent pas (codé dans le jeu).
MAIN = {
    "elytra": "Cadre d'objet du navire, dans une cité de l'End", "dragon_egg": "Sur le portail de l'End, après le dragon",
    "dragon_head": "Proue du navire, dans une cité de l'End", "dragon_breath": "Fiole dans le souffle du dragon",
    "nether_star": "Lâchée par le Wither", "wither_rose": "Un mob tué par le Wither", "milk_bucket": "Seau sur une vache, une chèvre ou une mooshroom",
    "water_bucket": "Seau dans de l'eau", "lava_bucket": "Seau dans de la lave", "powder_snow_bucket": "Seau dans de la neige poudreuse",
    "axolotl_bucket": "Seau d'eau sur un axolotl", "tadpole_bucket": "Seau d'eau sur un têtard", "salmon_bucket": "Seau d'eau sur un saumon",
    "cod_bucket": "Seau d'eau sur une morue", "pufferfish_bucket": "Seau d'eau sur un poisson-globe", "tropical_fish_bucket": "Seau d'eau sur un poisson tropical",
    "filled_map": "Utiliser une carte vierge", "honey_bottle": "Fiole sur une ruche pleine", "written_book": "Signer un livre et plume", 
    "trident": "Lâché par un noyé qui en tient un", "music_disc_creator_music_box": "Pot décoré cassé (chambre des épreuves)",
    "flow_pottery_sherd": "Coffre-fort de la chambre des épreuves", "guster_pottery_sherd": "Coffre-fort de la chambre des épreuves",
    "scrape_pottery_sherd": "Coffre-fort de la chambre des épreuves", "firework_star": "Établi : poudre à canon et colorants",
}
for i, t in MAIN.items():
    if i in O:
        S[i] = [s for s in S.get(i, []) if s[0] != "bloc"]
        S[i].insert(0, ["autre", t])

# Coffres : une ligne par structure, la meilleure chance.
for i, l in S.items():
    meilleurs = {}
    for s in l:
        if s[0] == "coffre": meilleurs[s[1]] = max(meilleurs.get(s[1], 0), s[2])
    autres = [s for s in l if s[0] != "coffre"]
    S[i] = autres + [["coffre", k, c] for k, c in sorted(meilleurs.items(), key=lambda x: -x[1])]

# ---------- villageois et marchand ambulant
# Le jeu calcule lui-même le prix d'un livre enchanté (niveau de l'enchantement, doublé pour un trésor) : 5 à 64 émeraudes.
PRIX_LIVRE = (5, 64)
TROC_CONNU = {"gives", "wants", "additional_wants", "given_item_modifier", "merchant_predicate", "double_trade_price_enchantments", "max_uses", "reputation_discount", "xp"}
def inconnu(f, quoi): sys.exit("troc inconnu dans " + f + " : " + quoi + ". Apprendre à le lire ici avant de refaire le relevé, sinon son prix serait faux.")
def demande(f, w):
    if not isinstance(w, dict) or set(w) - {"id", "count", "components"} or not isinstance(w.get("count", 1), (int, float)): inconnu(f, json.dumps(w))
    return [court(w["id"]), int(w.get("count", 1))]
NIVEAUX = ["", "Novice", "Apprenti", "Compagnon", "Expert", "Maître"]
for f in dans("data/minecraft/villager_trade/"):
    parties = f[len("data/minecraft/villager_trade/"):-5].split("/")
    prof = parties[0]
    t = lire(f)
    if set(t) - TROC_CONNU: inconnu(f, ", ".join(set(t) - TROC_CONNU))
    g = t.get("gives") or {}
    i = court(g.get("id", ""))
    if i not in O or i == "emerald": continue
    qui = "wandering_trader" if prof == "wandering_trader" else prof
    niveau = int(parties[1]) if len(parties) > 2 and parties[1].isdigit() else 0
    prix = demande(f, t["wants"])   # [objet, combien] ou [objet, du moins, au plus]
    effets = t.get("given_item_modifier") or []
    for m in effets if isinstance(effets, list) else [effets]:
        if not m.get("include_additional_cost_component"): continue
        if m["type"] == "minecraft:enchant_with_levels" and isinstance(m.get("levels"), dict) and "max" in m["levels"]:
            prix = [prix[0], prix[1] + int(m["levels"]["min"]), prix[1] + int(m["levels"]["max"])]
        elif m["type"] == "minecraft:enchant_randomly" and prix[1] == 0: prix = [prix[0], *PRIX_LIVRE]
        else: inconnu(f, m["type"])
    ajouter(i, ["troc", qui, niveau, prix] + ([demande(f, t["additional_wants"])] if "additional_wants" in t else []))

# ---------- noms des monstres, des métiers, des blocs cassés (pour la page)
NOMS = {}
for l in S.values():
    for s in l:
        if s[0] == "monstre": NOMS["m:" + s[1]] = FR.get("entity.minecraft." + s[1], s[1])
        if s[0] == "troc": NOMS["t:" + s[1]] = FR.get("entity.minecraft.villager." + s[1]) or FR.get("entity.minecraft." + s[1]) or {"smith": "Forgeron"}.get(s[1], s[1])

# Ne garder que les objets qu'on peut avoir en survie (recette ou source), triés par nom.
garder = {i for i in O if i in R or i in S}
for l in R.values():
    for e in l:
        for x in json.dumps(e).split('"'):
            if x in O: garder.add(x)
# Ce que fait un objet pas évident (descriptions-minecraft.json, écrites à la main) : champ « d ».
import re
DESC = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "descriptions-minecraft.json"), encoding="utf-8"))
for i in sorted(set(DESC["objets"]) - garder): print("description sans objet :", i, file=sys.stderr)
for i in garder:
    d = DESC["objets"].get(i) or next((t for motif, t in DESC["familles"] if re.search(motif, i)), None)
    if d: O[i]["d"] = d
sortie = {
    "version": VERSION,
    "objets": {i: O[i] for i in sorted(garder, key=lambda i: (O[i]["n"], i))},
    "recettes": {i: R[i] for i in R if i in garder},
    "sources": {i: S[i] for i in S if i in garder},
    "etiquettes": {k: v for k, v in ETIQ.items() if v},
    "noms": NOMS,
    "niveaux": NIVEAUX,
}
json.dump(sortie, open(SORTIE, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
print(len(sortie["objets"]), "objets,", sum(len(l) for l in R.values()), "recettes,", len(S), "avec une source ->", SORTIE)
