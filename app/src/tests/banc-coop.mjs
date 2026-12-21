// Banc de la conversion d'une partie Palworld en coop (coop/coop.js) : un petit monde fabriqué ici, où
// chaque endroit qui porte l'identifiant de l'hôte est connu, plus des leurres (les mêmes octets
// ailleurs) qui ne doivent pas bouger. Aucun réseau, aucun fichier écrit.
// Usage : node banc-coop.mjs <dépôt> [<dossier d'une vraie partie en coop, sous SaveGames/<compte Steam>/>]
import { readFileSync, readdirSync } from "node:fs";
import { basename, dirname, join, resolve } from "node:path";
import { pathToFileURL } from "node:url";

const [, , depot, partie] = process.argv;
const { convertir, fermer, ouvrir, octetsUid, uidSteam, UID_HOTE } = await import(pathToFileURL(resolve(depot, "app/src/coop/coop.js")));
const moduleOoz = new WebAssembly.Module(readFileSync(join(depot, "app/src/worker/ooz.wasm")));
let ok = 0, ko = 0;
const verifie = (nom, bon, detail) => { console.log((bon ? "OK    " : "ECHEC ") + nom + (bon || detail === undefined ? "" : " : " + JSON.stringify(detail))); if (bon) ok++; else ko++; };

const u8 = (n) => Buffer.from([n]);
const u32 = (n) => { const b = Buffer.alloc(4); b.writeUInt32LE(n >>> 0); return b; };
const u64 = (n) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(n)); return b; };
const t = (s) => Buffer.concat([u32(s.length + 1), Buffer.from(s, "latin1"), u8(0)]);
const c = (...m) => Buffer.concat(m);
const prop = (nom, type, contenu, tete = Buffer.alloc(0)) => c(t(nom), t(type), u64(contenu.length), tete, u8(0), contenu);
const st = (nom, type, contenu) => prop(nom, "StructProperty", contenu, c(t(type), Buffer.alloc(16)));
const guid = (nom, g) => st(nom, "Guid", g);
const enumeration = (nom, type, x) => prop(nom, "EnumProperty", t(x), t(type));
const map = (nom, cle, l) => prop(nom, "MapProperty", c(u32(0), u32(l.length), ...l), c(t(cle), t("StructProperty")));
const brut = (nom, o) => prop(nom, "ArrayProperty", c(u32(o.length), o), t("ByteProperty"));
const liste = (nom, type, l) => { const corps = c(...l);
  return prop(nom, "ArrayProperty", c(u32(l.length), t(nom), t("StructProperty"), u64(corps.length), t(type), Buffer.alloc(17), corps), t("StructProperty")); };
const props = (...l) => c(...l, t("None"));
const gvas = (...l) => new Uint8Array(c(u32(0x53415647), u32(3), Buffer.alloc(8), Buffer.alloc(10), t("x"), u32(0), u32(0), t("x"), props(...l), u32(0)));

const STEAM = "76561190000000001", UID = uidSteam(STEAM);
const H = Buffer.from(octetsUid(UID_HOTE)), N = Buffer.from(octetsUid(UID)), ZERO = Buffer.alloc(16);
const POTE = Buffer.from(octetsUid("2B00B1E5" + "0".repeat(24)));
const id = (n) => Buffer.alloc(16, n);
const MOI = id(0xa1), PAL = id(0xa2), PAL_RANGE = id(0xa3), LUI = id(0xa4), INCONNU = id(0xa5);

// Le même monde avant et après : `h` l'identifiant de l'hôte, `r` celui sous lequel son vieux pal est rangé.
function monde(h, r, { guilde = 2 } = {}) {
  const perso = (joueur, instance, ...p) => c(props(guid("PlayerUId", joueur), guid("InstanceId", instance)),
    props(brut("RawData", c(props(st("SaveParameter", "PalIndividualCharacterSaveParameter", props(...p))), Buffer.alloc(24)))));
  const pal = (proprio, anciens) => [guid("OwnerPlayerUId", proprio), liste("OldOwnerPlayerUIds", "Guid", anciens), guid("LastNickNameModifierPlayerUid", proprio)];
  const membre = (g, nom) => c(g, u64(5), t(nom), u8(1));
  const equipe = c(id(9), t("GROUPE"), u32(5), h, MOI, r, PAL_RANGE, ZERO, PAL, POTE, LUI, H, INCONNU, u8(0), u32(0), u32(1), id(8), u32(0), u32(3), u32(1), id(7), t("Guilde"),
    h, u32(1), Buffer.alloc(44, 3), h, u32(2), Buffer.alloc(2), u32(0), h, u32(guilde), membre(POTE, "pote"), membre(h, "moi"), Buffer.alloc(8));
  const objet = (nom, par, concret, module) => props(prop("MapObjectId", "NameProperty", t(nom)),
    st("Model", "M", props(brut("RawData", c(Buffer.alloc(200, 5), par, H, Buffer.alloc(29))))),
    st("ConcreteModel", "C", props(brut("RawData", concret), map("ModuleMap", "EnumProperty", [c(t("PasswordLock"), props(brut("RawData", module)))]))));
  const serrure = c(u8(1), t("1234"), u32(2), h, u32(0), u32(1), POTE, u32(1), u32(0));
  return gvas(st("worldSaveData", "W", props(
    map("CharacterSaveParameterMap", "StructProperty", [
      perso(h, MOI, prop("IsPlayer", "BoolProperty", Buffer.alloc(0), u8(1)), guid("LastNickNameModifierPlayerUid", h)),
      perso(ZERO, PAL, ...pal(h, [POTE, h])), perso(r, PAL_RANGE, ...pal(h, [h])), perso(POTE, LUI), perso(ZERO, id(0xa6), ...pal(POTE, [h]))]),
    map("GroupSaveDataMap", "StructProperty", [c(id(9), props(enumeration("GroupType", "EPalGroupType", "EPalGroupType::Guild"), brut("RawData", equipe)))]),
    liste("MapObjectSaveData", "PalMapObjectSaveData", [
      objet("Wooden_wall", h, c(id(1), id(2), H), c(Buffer.alloc(17), H, Buffer.alloc(8))),
      objet("Signboard", POTE, c(id(1), id(2), u32(0), t("coucou"), h, u32(0)), serrure)]),
    map("CharacterContainerSaveData", "StructProperty", [c(props(guid("ID", id(4))), props(brut("RawData", c(r, PAL_RANGE, H, INCONNU))))]),
    guid("Leurre", H))));
}
const joueur = (h) => gvas(st("SaveData", "S", props(guid("PlayerUId", h), st("IndividualId", "I", props(guid("PlayerUId", h), guid("InstanceId", MOI))), guid("Leurre", H))));
const coffre = (h) => gvas(liste("SaveParameterArray", "P", [props(guid("OwnerPlayerUId", h)), props(guid("OwnerPlayerUId", POTE))]));
const flottant = (nom, x) => { const b = Buffer.alloc(4); b.writeFloatLE(x); return prop(nom, "FloatProperty", b); };
const options = gvas(st("OptionWorldData", "O", props(st("Settings", "R", props(flottant("ExpRate", 0.5),
  enumeration("DeathPenalty", "E", "EPalOptionWorldDeathPenalty::All"), prop("bAutoResetGuildNoOnlinePlayers", "BoolProperty", Buffer.alloc(0), u8(1)),
  prop("ServerPassword", "StrProperty", t("secret")))))));

const J = "Players/", hote = J + UID_HOTE + ".sav", coffreHote = J + UID_HOTE + "_dps.sav", dpsPote = J + "2B00B1E5" + "0".repeat(24) + "_dps.sav";
const essai = async (contenus, steamId = STEAM) => {
  const f = {};
  for (const [k, v] of Object.entries(contenus)) f[k] = await fermer(v);
  return convertir({ fichiers: Object.keys(f), lire: async (k) => f[k], steamId, moduleOoz });
};
const base = { "Level.sav": monde(H, H), [hote]: joueur(H), [coffreHote]: coffre(H), [dpsPote]: coffre(POTE), "WorldOption.sav": options };
const memes = async (sortie, attendu) => !!sortie && Buffer.compare(await ouvrir(sortie, moduleOoz), attendu) === 0;

{
  const r = await essai(base);
  // Un seul octet de travers (oublié ou leurre touché) et ces comparaisons échouent.
  verifie("monde : l'hôte partout, ses pals rangés comme les autres, les leurres intacts", await memes(r.sorties.get("Level.sav"), monde(N, ZERO)), r.bilan);
  verifie("fichier de l'hôte", await memes(r.sorties.get(J + UID + ".sav"), joueur(N)));
  verifie("coffre dimensionnel de l'hôte", await memes(r.sorties.get(J + UID + "_dps.sav"), coffre(N)));
  verifie("coffre du pote : pas réécrit", !r.sorties.has(dpsPote));
  verifie("fichiers de l'ancien identifiant à retirer", r.retires.join() === [hote, coffreHote].join(), r.retires);
  verifie("réglages du jeu seulement", JSON.stringify(r.reglages) === '{"ExpRate":"0.500000","DeathPenalty":"All"}', r.reglages);
}
const refuse = async (nom, contenus, steamId) => { let e = null; try { await essai(contenus, steamId); } catch (x) { e = x; } verifie("refusé : " + nom, !!e); };
await refuse("guilde d'une forme inconnue", { ...base, "Level.sav": monde(H, H, { guilde: 9 }) });
await refuse("personnage de l'hôte absent du monde", { ...base, "Level.sav": monde(POTE, POTE) });
await refuse("l'hôte a déjà un personnage à son identifiant", { ...base, [J + UID + ".sav"]: joueur(N) });
await refuse("compte Steam invalide", base, "123");

if (partie) {
  const dossier = resolve(partie), lire = async (f) => new Uint8Array(readFileSync(join(dossier, f)));
  const fichiers = readdirSync(dossier).filter((f) => f.endsWith(".sav")).concat(readdirSync(join(dossier, "Players")).map((f) => J + f));
  const r = await convertir({ fichiers, lire, steamId: basename(dirname(dossier)), moduleOoz });
  verifie("vraie partie : " + JSON.stringify(r.bilan), r.bilan.personnage === 1 && r.bilan.guilde >= 1 && r.bilan.constructions > 0);
}
console.log("\n" + ok + " réussis, " + ko + " en échec");
process.exit(ko ? 1 : 0);
