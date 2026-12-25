//! Dessin de la carte du site : une région Minecraft (.mca) donne une image de 512 × 512, un pixel par bloc,
//! et seize images réduites quatre fois en font une « vue » de loin. Appelé par cloudex-serveurs.js (carte.wasm,
//! construire.sh). Un morceau abîmé est sauté, jamais une erreur.
use std::cell::RefCell;
use std::collections::HashMap;
use std::io::{Read, Write};

const T: usize = 512;
const VIDE: i32 = -32768;
/// Un chunk pré-généré n'est dessiné que si un joueur y est passé, ou à ce nombre de chunks.
const PRES_HABITE: i32 = 2;

type Rvb = [f64; 3];

#[derive(Clone, Copy, PartialEq)]
enum Teinte { Aucune, Herbe, Feuillage, Eau, Fixe(Rvb) }

/// Couleurs du jeu, données une fois par le Worker (voir `regler`).
#[derive(Default)]
pub struct Couleurs {
    blocs: HashMap<String, (Rvb, Teinte)>,
    biomes: HashMap<String, (Rvb, Rvb)>,
    eaux: HashMap<String, Rvb>,
}

fn rvb(h: &str) -> Option<Rvb> {
    let p = |i: usize| h.get(i..i + 2).and_then(|x| u8::from_str_radix(x, 16).ok()).map(f64::from);
    Some([p(0)?, p(2)?, p(4)?])
}

impl Couleurs {
    /// Trois lignes : « bloc:rrvvbb[h|f|e|s|b],… », « biome:herbe:feuillage,… », « biome:eau,… ».
    pub fn lire(texte: &str) -> Couleurs {
        let mut c = Couleurs::default();
        let mut lignes = texte.split('\n');
        for e in lignes.next().unwrap_or("").split(',') {
            let Some((nom, v)) = e.split_once(':') else { continue };
            let Some(couleur) = rvb(v) else { continue };
            let teinte = match v.as_bytes().get(6) {
                Some(b'h') => Teinte::Herbe,
                Some(b'f') => Teinte::Feuillage,
                Some(b'e') => Teinte::Eau,
                Some(b's') => Teinte::Fixe([97., 153., 97.]),
                Some(b'b') => Teinte::Fixe([128., 167., 85.]),
                _ => Teinte::Aucune,
            };
            c.blocs.insert(nom.into(), (couleur, teinte));
        }
        for e in lignes.next().unwrap_or("").split(',') {
            let mut p = e.split(':');
            if let (Some(n), Some(h), Some(f)) = (p.next(), p.next().and_then(rvb), p.next().and_then(rvb)) { c.biomes.insert(n.into(), (h, f)); }
        }
        for e in lignes.next().unwrap_or("").split(',') {
            if let Some((n, Some(v))) = e.split_once(':').map(|(n, v)| (n, rvb(v))) { c.eaux.insert(n.into(), v); }
        }
        c
    }

    fn du_bloc(&self, (c, teinte): (Rvb, Teinte), biome: &str) -> Rvb {
        let t = match teinte {
            Teinte::Aucune => return c,
            Teinte::Fixe(t) => t,
            Teinte::Eau => self.eaux.get(biome).copied().unwrap_or([63., 118., 228.]),
            Teinte::Herbe => self.biomes.get(biome).map_or([145., 189., 89.], |b| b.0),
            Teinte::Feuillage => self.biomes.get(biome).map_or([119., 171., 47.], |b| b.1),
        };
        [c[0] * t[0] / 255., c[1] * t[1] / 255., c[2] * t[2] / 255.]
    }
}

// ---------- NBT : seulement les clés utiles à la carte, le reste est sauté ----------

const CLES: [&[u8]; 14] = [b"Status", b"InhabitedTime", b"sections", b"Heightmaps", b"MOTION_BLOCKING", b"yPos", b"Y",
    b"block_states", b"palette", b"data", b"biomes", b"Name", b"id", b""];

enum Nbt<'a> { Nombre(f64), Texte(&'a str), Octets(&'a [u8]), Liste(Vec<Nbt<'a>>), Compose(Vec<(&'a [u8], Nbt<'a>)>), Rien }

impl<'a> Nbt<'a> {
    fn cle(&self, nom: &str) -> &Nbt<'a> {
        if let Nbt::Compose(l) = self { if let Some((_, v)) = l.iter().find(|(n, _)| *n == nom.as_bytes()) { return v; } }
        &Nbt::Rien
    }
    fn nombre(&self) -> Option<f64> { if let Nbt::Nombre(n) = self { Some(*n) } else { None } }
    fn texte(&self) -> &'a str { if let Nbt::Texte(t) = self { t } else { "" } }
    fn octets(&self) -> Option<&'a [u8]> { match self { Nbt::Octets(o) if !o.is_empty() => Some(o), _ => None } }
    fn liste(&self) -> &[Nbt<'a>] { if let Nbt::Liste(l) = self { l } else { &[] } }
}

// Un chunk ouvert : 16 Mo et un million de valeurs au plus (NBT_MAX, dans cloudex-serveurs.js). Au-delà, il n'est pas dessiné.
const CHUNK_MAX: u64 = 16 * 1024 * 1024;
const VALEURS_MAX: usize = 1_000_000;
/// Octets ouverts pour une région entière : une vraie, pleine, en fait quelques centaines de Mo.
const REGION_MAX: usize = 1 << 30;
/// Hauteurs de Minecraft, en sections (un octet dans le jeu).
const SECTIONS: std::ops::RangeInclusive<f64> = -128.0..=127.0;

struct Lecteur<'a> { o: &'a [u8], i: usize, reste: usize }

impl<'a> Lecteur<'a> {
    fn prendre(&mut self, n: usize) -> Option<&'a [u8]> {
        let r = self.o.get(self.i..self.i.checked_add(n)?)?;
        self.i += n;
        Some(r)
    }
    fn fixe<const N: usize>(&mut self) -> Option<[u8; N]> { self.prendre(N)?.try_into().ok() }
    fn octet(&mut self) -> Option<u8> { Some(self.prendre(1)?[0]) }
    fn longueur(&mut self) -> Option<usize> { usize::try_from(i32::from_be_bytes(self.fixe()?)).ok() }
    fn chaine(&mut self) -> Option<&'a [u8]> { let n = u16::from_be_bytes(self.fixe()?); self.prendre(n as usize) }

    fn sauter(&mut self, sorte: u8, fond: u32) -> Option<()> {
        if fond > 64 { return None; }
        let n = match sorte {
            1 => 1, 2 => 2, 3 | 5 => 4, 4 | 6 => 8,
            7 => self.longueur()?,
            8 => { self.chaine()?; 0 }
            9 => {
                let (t, n) = (self.octet()?, i32::from_be_bytes(self.fixe()?));
                if t != 0 { for _ in 0..n { self.sauter(t, fond + 1)?; } }
                0
            }
            10 => loop {
                let t = self.octet()?;
                if t == 0 { break 0; }
                self.chaine()?;
                self.sauter(t, fond + 1)?;
            },
            11 => self.longueur()?.checked_mul(4)?,
            12 => self.longueur()?.checked_mul(8)?,
            _ => return None,
        };
        self.prendre(n).map(|_| ())
    }

    fn valeur(&mut self, sorte: u8, fond: u32) -> Option<Nbt<'a>> {
        if fond > 64 { return None; }
        self.reste = self.reste.checked_sub(1)?;
        Some(match sorte {
            1 => Nbt::Nombre(self.octet()? as i8 as f64),
            2 => Nbt::Nombre(i16::from_be_bytes(self.fixe()?) as f64),
            3 => Nbt::Nombre(i32::from_be_bytes(self.fixe()?) as f64),
            4 => Nbt::Nombre(i64::from_be_bytes(self.fixe()?) as f64),
            8 => Nbt::Texte(std::str::from_utf8(self.chaine()?).unwrap_or("")),
            9 => {
                let (t, n) = (self.octet()?, i32::from_be_bytes(self.fixe()?));
                let mut l = Vec::new();
                if t != 0 { for _ in 0..n { l.push(self.valeur(t, fond + 1)?); } }
                Nbt::Liste(l)
            }
            10 => {
                let mut l = Vec::new();
                loop {
                    let t = self.octet()?;
                    if t == 0 { break; }
                    let nom = self.chaine()?;
                    if CLES.contains(&nom) { l.push((nom, self.valeur(t, fond + 1)?)); } else { self.sauter(t, fond + 1)?; }
                }
                Nbt::Compose(l)
            }
            12 => { let n = self.longueur()?.checked_mul(8)?; Nbt::Octets(self.prendre(n)?) }
            _ => { self.sauter(sorte, fond)?; Nbt::Rien }
        })
    }
}

fn lire_nbt(o: &[u8]) -> Option<Nbt<'_>> {
    let mut l = Lecteur { o, i: 0, reste: VALEURS_MAX };
    let sorte = l.octet()?;
    l.chaine()?;
    l.valeur(sorte, 0)
}

/// Une valeur d'un tableau de longs « tassés » (sans chevauchement, depuis 1.16).
fn tassee(o: &[u8], bits: usize, i: usize) -> usize {
    let par_long = 64 / bits;
    let p = i / par_long * 8;
    let Some(long) = o.get(p..p + 8) else { return 0 };
    ((u64::from_be_bytes(long.try_into().unwrap()) >> (i % par_long * bits)) & ((1 << bits) - 1)) as usize
}
fn bits_pour(n: usize) -> usize { (usize::BITS - (n - 1).leading_zeros()) as usize }

// ---------- sections ----------

/// Un bloc de palette, reconnu une fois pour toutes.
#[derive(Clone, Copy)]
struct Bloc { rien: bool, eau: bool, dans_eau: bool, couleur: Option<(Rvb, Teinte)> }
const AIR: Bloc = Bloc { rien: true, eau: false, dans_eau: false, couleur: None };

/// « minecraft:x », ou un composé ({ Name }, { id, properties } ou { "": nom } sur 26.x).
fn nom_palette<'a>(v: &Nbt<'a>) -> &'a str {
    let n = match v {
        Nbt::Texte(t) => t,
        _ => ["Name", "id", ""].iter().map(|c| v.cle(c).texte()).find(|t| !t.is_empty()).unwrap_or(""),
    };
    n.strip_prefix("minecraft:").unwrap_or(n)
}

struct Section<'a> { vide: bool, blocs: Vec<Bloc>, bits: usize, data: Option<&'a [u8]>, biomes: Vec<&'a str>, bits_biomes: usize, data_biomes: Option<&'a [u8]> }

impl<'a> Section<'a> {
    fn lire(s: &Nbt<'a>, c: &Couleurs) -> Option<Section<'a>> {
        let etats = s.cle("block_states");
        let palette = etats.cle("palette").liste();
        if palette.is_empty() { return None; }
        let blocs: Vec<Bloc> = palette.iter().map(|p| {
            let n = nom_palette(p);
            let eau = matches!(n, "water" | "bubble_column");
            Bloc {
                rien: matches!(n, "air" | "cave_air" | "void_air" | "light" | "barrier" | "structure_void"),
                eau,
                dans_eau: eau || matches!(n, "seagrass" | "tall_seagrass" | "kelp" | "kelp_plant"),
                couleur: c.blocs.get(n).copied(),
            }
        }).collect();
        let b = s.cle("biomes");
        let mut biomes: Vec<&str> = b.cle("palette").liste().iter().map(nom_palette).collect();
        if biomes.is_empty() { biomes.push("plains"); }
        Some(Section {
            vide: blocs.len() == 1 && blocs[0].rien,
            bits: bits_pour(blocs.len()).max(4),
            data: if blocs.len() > 1 { etats.cle("data").octets() } else { None },
            bits_biomes: bits_pour(biomes.len()),
            data_biomes: if biomes.len() > 1 { b.cle("data").octets() } else { None },
            blocs, biomes,
        })
    }
    fn bloc(&self, x: usize, y: usize, z: usize) -> Bloc {
        match self.data { Some(d) => self.blocs.get(tassee(d, self.bits, y << 8 | z << 4 | x)).copied().unwrap_or(AIR), None => self.blocs[0] }
    }
    fn biome(&self, x: usize, y: usize, z: usize) -> &'a str {
        match self.data_biomes {
            Some(d) => self.biomes.get(tassee(d, self.bits_biomes, (y >> 2) << 4 | (z >> 2) << 2 | x >> 2)).copied().unwrap_or("plains"),
            None => self.biomes[0],
        }
    }
}

struct Colonne<'a> { sections: Vec<Option<Section<'a>>>, bas: i32 }
impl<'a> Colonne<'a> {
    fn section(&self, y: i32) -> Option<&Section<'a>> { self.sections.get(usize::try_from((y >> 4) - self.bas).ok()?)?.as_ref() }
    fn bloc(&self, x: usize, y: i32, z: usize) -> Bloc {
        match self.section(y) { Some(s) if !s.vide => s.bloc(x, (y & 15) as usize, z), _ => AIR }
    }
}

// ---------- région ----------

fn decompresser(o: &[u8], k: usize, sortie: &mut Vec<u8>) -> Option<()> {
    sortie.clear();
    let loc = u32::from_be_bytes(o.get(4 * k..4 * k + 4)?.try_into().ok()?);
    let debut = (loc >> 8) as usize * 4096;
    if debut == 0 { return None; }
    let longueur = u32::from_be_bytes(o.get(debut..debut + 4)?.try_into().ok()?) as usize;
    let brut = o.get(debut + 5..(debut + 4).checked_add(longueur)?.min(o.len()))?;
    match o[debut + 4] {
        2 => flate2::read::ZlibDecoder::new(brut).take(CHUNK_MAX + 1).read_to_end(sortie).ok()?,
        1 => flate2::read::GzDecoder::new(brut).take(CHUNK_MAX + 1).read_to_end(sortie).ok()?,
        3 => { sortie.extend_from_slice(brut); 0 }
        _ => return None,
    };
    if sortie.len() as u64 > CHUNK_MAX { return None; }
    Some(())
}

/// `filtre` : 1 pour chaque chunk pré-généré (vide : aucun).
pub fn region(o: &[u8], nether: bool, filtre: &[u8], c: &Couleurs) -> Vec<u8> {
    let mut haut = vec![VIDE; T * T];
    let mut pix = vec![0u8; T * T * 4];
    let mut eau = vec![false; T * T];
    let mut habite = [false; 1024];
    let (mut m, mut reste) = (Vec::new(), REGION_MAX);
    for k in 0..1024 {
        let ouvert = decompresser(o, k, &mut m).is_some();
        let Some(r) = reste.checked_sub(m.len()) else { break };
        reste = r;
        if !ouvert { continue; }
        let Some(n) = lire_nbt(&m) else { continue };
        let statut = n.cle("Status").texte();
        if !statut.is_empty() && !statut.ends_with("full") { continue; }
        habite[k] = n.cle("InhabitedTime").nombre().is_some_and(|t| t > 0.);
        dessiner_chunk(&n, k, nether, c, &mut pix, &mut haut, &mut eau);
    }
    if filtre.len() == 1024 { cacher_pregeneres(filtre, &habite, &mut pix, &mut haut, &mut eau); }
    relief(&mut pix, &haut, &eau);
    pix
}

fn dessiner_chunk(n: &Nbt, k: usize, nether: bool, c: &Couleurs, pix: &mut [u8], haut: &mut [i32], eau: &mut [bool]) {
    let hors = |y: &Nbt| y.nombre().is_some_and(|y| !SECTIONS.contains(&y));
    if hors(n.cle("yPos")) || n.cle("sections").liste().iter().any(|s| hors(s.cle("Y"))) { return; }
    let lues: Vec<(i32, Section)> = n.cle("sections").liste().iter()
        .filter_map(|s| Some((s.cle("Y").nombre()? as i32, Section::lire(s, c)?))).collect();
    let (Some(bas), Some(sommet)) = (lues.iter().map(|s| s.0).min(), lues.iter().map(|s| s.0).max()) else { return };
    let mut col = Colonne { sections: (bas..=sommet).map(|_| None).collect(), bas };
    for (y, s) in lues { col.sections[(y - bas) as usize] = Some(s); }
    let y_min = n.cle("yPos").nombre().map_or(bas, |y| y as i32) * 16;
    let y_haut = (sommet + 1) * 16 - 1;
    // Bits par colonne : selon la hauteur du monde (9 d'habitude), lus dans la longueur du tableau. 11 et 12 y font la même.
    let hauteurs = n.cle("Heightmaps").cle("MOTION_BLOCKING").octets().and_then(|h| Some((h, (1..=12usize)
        .find(|&b| 256usize.div_ceil(64 / b) * 8 == h.len() && (b != 11 || y_haut + 1 - y_min < 2048))?)));
    for z in 0..16 { for x in 0..16 {
        let depart = if nether {
            // Sous le plafond : jusqu'au premier vide, puis jusqu'au premier bloc.
            let (mut y, mut vu) = (y_haut.min(126), false);
            while y >= y_min {
                if col.section(y).is_some_and(|s| s.vide) { vu = true; y = (y & !15) - 1; continue; }
                if col.bloc(x, y, z).couleur.is_none() { vu = true } else if vu { break }
                y -= 1;
            }
            y
        } else if let Some((h, bits)) = hauteurs {
            match tassee(h, bits, z << 4 | x) as i32 { 0 => continue, h => y_min + h - 1 }
        } else {
            let mut y = y_haut;
            while y >= y_min && col.bloc(x, y, z).rien { y -= 1 }
            y
        };
        if depart < y_min { continue; }
        // Un bloc sans couleur connue (torche…) laisse voir celui du dessous.
        let (mut y, mut b) = (depart, col.bloc(x, depart, z));
        while y > y_min && b.couleur.is_none() { y -= 1; b = col.bloc(x, y, z); }
        let Some(couleur) = b.couleur else { continue };
        let biome = col.section(y).map_or("plains", |s| s.biome(x, (y & 15) as usize, z));
        let mut v = c.du_bloc(couleur, biome);
        let i = ((k >> 5) * 16 + z) * T + (k & 31) * 16 + x;
        if b.eau || couleur.1 == Teinte::Eau {
            let (mut p, mut fond, mut y2) = (0., None, y - 1);
            while y2 > y_min && p < 24. {
                let b = col.bloc(x, y2, z);
                if !b.dans_eau { fond = b.couleur.map(|f| c.du_bloc(f, biome)); break; }
                p += 1.;
                y2 -= 1;
            }
            eau[i] = true;
            let a = (0.55f64 + p * 0.04).clamp(0.45, 0.92);
            if let Some(f) = fond { for j in 0..3 { v[j] = v[j] * a + f[j] * (1. - a); } }
            for x in &mut v { *x *= 1. - (p * 0.018f64).min(0.35); }
        }
        haut[i] = y;
        for j in 0..3 { pix[i * 4 + j] = v[j] as u8; }
        pix[i * 4 + 3] = 255;
    } }
}

fn cacher_pregeneres(filtre: &[u8], habite: &[bool; 1024], pix: &mut [u8], haut: &mut [i32], eau: &mut [bool]) {
    for k in 0..1024usize {
        let (cx, cz) = ((k & 31) as i32, (k >> 5) as i32);
        let pres = || (-PRES_HABITE..=PRES_HABITE).any(|dz| (-PRES_HABITE..=PRES_HABITE).any(|dx| {
            let (x, z) = (cx + dx, cz + dz);
            (0..32).contains(&x) && (0..32).contains(&z) && habite[(z << 5 | x) as usize]
        }));
        if filtre[k] == 0 || pres() { continue; }
        for z in 0..16 { for x in 0..16 {
            let i = (cz as usize * 16 + z) * T + cx as usize * 16 + x;
            haut[i] = VIDE; eau[i] = false; pix[i * 4 + 3] = 0;
        } }
    }
}

/// Plus clair si la colonne dépasse sa voisine du nord-ouest, plus sombre sinon (pas sur l'eau).
fn relief(pix: &mut [u8], haut: &[i32], eau: &[bool]) {
    for z in 0..T { for x in 0..T {
        let i = z * T + x;
        if pix[i * 4 + 3] == 0 || eau[i] || i == 0 { continue; }
        let v = haut[if z == 0 { i - 1 } else if x == 0 { i - T } else { i - T - 1 }];
        if v == VIDE { continue; }
        let f = (1. + (haut[i] - v) as f64 * 0.06).clamp(0.72, 1.18);
        if f != 1. { for p in &mut pix[i * 4..i * 4 + 3] { *p = (*p as f64 * f).min(255.) as u8; } }
    } }
}

// ---------- images ----------

pub fn png(pix: &[u8]) -> Vec<u8> {
    // Sans filtre (0) : plus petit que « Sub » sur ces aplats de couleur.
    let mut brut = Vec::with_capacity((T * 4 + 1) * T);
    for ligne in pix.chunks_exact(T * 4) {
        brut.push(0);
        brut.extend_from_slice(ligne);
    }
    let mut z = flate2::write::ZlibEncoder::new(Vec::new(), flate2::Compression::new(6));
    let _ = z.write_all(&brut);
    let z = z.finish().unwrap_or_default();
    let mut o = vec![137, 80, 78, 71, 13, 10, 26, 10];
    let mut bloc = |sorte: &[u8], data: &[u8]| {
        o.extend((data.len() as u32).to_be_bytes());
        let debut = o.len();
        o.extend(sorte);
        o.extend(data);
        let crc = crc32fast::hash(&o[debut..]);
        o.extend(crc.to_be_bytes());
    };
    let t = (T as u32).to_be_bytes();
    bloc(b"IHDR", &[&t[..], &t[..], &[8, 6, 0, 0, 0]].concat());
    bloc(b"IDAT", &z);
    bloc(b"IEND", &[]);
    o
}

/// Relit une image de `png` (et elle seule).
pub fn relire(o: &[u8]) -> Option<Vec<u8>> {
    let mut i = 8;
    loop {
        let n = u32::from_be_bytes(o.get(i..i + 4)?.try_into().ok()?) as usize;
        if o.get(i + 4..i + 8)? != b"IDAT" { i = i.checked_add(n)?.checked_add(12)?; continue; }
        let mut brut = Vec::with_capacity((T * 4 + 1) * T);
        flate2::read::ZlibDecoder::new(o.get(i + 8..(i + 8).checked_add(n)?)?).read_to_end(&mut brut).ok()?;
        if brut.len() != (T * 4 + 1) * T { return None; }
        return Some(brut.chunks_exact(T * 4 + 1).flat_map(|ligne| &ligne[1..]).copied().collect());
    }
}

/// Une vue de loin : jusqu'à seize images, chacune réduite quatre fois et posée à sa place (0 à 3).
pub fn vue<'a>(images: impl Iterator<Item = (usize, usize, &'a [u8])>) -> Vec<u8> {
    let mut pix = vec![0u8; T * T * 4];
    for (cx, cz, image) in images {
        let Some(src) = relire(image) else { continue };
        if cx > 3 || cz > 3 { continue; }
        for z in 0..T / 4 { for x in 0..T / 4 {
            // Moyenne pondérée par l'opacité : le vide n'assombrit pas les bords.
            let (mut s, mut a) = ([0u32; 3], 0u32);
            for dz in 0..4 { for dx in 0..4 {
                let p = &src[((z * 4 + dz) * T + x * 4 + dx) * 4..][..4];
                a += p[3] as u32;
                for j in 0..3 { s[j] += p[j] as u32 * p[3] as u32; }
            } }
            if a == 0 { continue; }
            let i = ((cz * T / 4 + z) * T + cx * T / 4 + x) * 4;
            for j in 0..3 { pix[i + j] = (s[j] / a) as u8; }
            pix[i + 3] = (a / 16) as u8;
        } }
    }
    pix
}

// ---------- appels du Worker ----------
// Il écrit son entrée dans `alloue(n)`, appelle, puis lit `sortie()` ; l'entrée est libérée par l'appel.

thread_local! {
    static COULEURS: RefCell<Couleurs> = RefCell::default();
    static SORTIE: RefCell<Vec<u8>> = const { RefCell::new(Vec::new()) };
}

#[no_mangle]
pub extern "C" fn alloue(n: usize) -> *mut u8 { Box::into_raw(vec![0u8; n].into_boxed_slice()) as *mut u8 }

/// # Safety
/// `p` vient de `alloue(n)` et n'a pas encore servi.
unsafe fn reprendre(p: *mut u8, n: usize) -> Box<[u8]> { Box::from_raw(std::ptr::slice_from_raw_parts_mut(p, n)) }

fn rendre(image: Vec<u8>) -> usize { let n = image.len(); SORTIE.with(|s| *s.borrow_mut() = image); n }

#[no_mangle]
pub extern "C" fn sortie() -> *const u8 { SORTIE.with(|s| s.borrow().as_ptr()) }

/// # Safety
/// Voir `reprendre`.
#[no_mangle]
pub unsafe extern "C" fn regler(p: *mut u8, n: usize) {
    let c = Couleurs::lire(&String::from_utf8_lossy(&reprendre(p, n)));
    COULEURS.with(|x| *x.borrow_mut() = c);
}

/// Entrée : le filtre (1024 octets, tous nuls s'il n'y en a pas), puis la région. Rend la taille du PNG.
/// # Safety
/// Voir `reprendre`.
#[no_mangle]
pub unsafe extern "C" fn dessiner(p: *mut u8, n: usize, nether: u32) -> usize {
    let o = reprendre(p, n);
    let (filtre, mca) = o.split_at(n.min(1024));
    rendre(COULEURS.with(|c| png(&region(mca, nether != 0, filtre, &c.borrow()))))
}

/// Entrée : pour chaque image, sa place (x, z : un octet chacun), sa taille (4 octets, gros-boutiste), ses octets.
/// # Safety
/// Voir `reprendre`.
#[no_mangle]
pub unsafe extern "C" fn assembler(p: *mut u8, n: usize) -> usize {
    let o = reprendre(p, n);
    let mut i = 0;
    rendre(png(&vue(std::iter::from_fn(|| {
        let t = o.get(i..i + 6)?;
        let fin = (i + 6).checked_add(u32::from_be_bytes(t[2..].try_into().ok()?) as usize)?;
        let image = o.get(i + 6..fin)?;
        i = fin;
        Some((t[0] as usize, t[1] as usize, image))
    }))))
}
