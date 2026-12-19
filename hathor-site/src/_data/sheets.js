// Back office : Google Sheet « Ensemble Hathor – Gestion du site »
// Onglets lus : Concerts, Répétitions, Infos. Le fichier doit être partagé « Tous les utilisateurs disposant du lien : lecteur ».
// ID du fichier : variable d'environnement SHEET_ID (secret GitHub). Sans SHEET_ID, en local : données d'exemple de sample-data/.
import { parse } from "csv-parse/sync";
import { readFileSync } from "node:fs";

const TABS = { concerts: "Concerts", repetitions: "Répétitions", infos: "Infos" };

const norm = (s) => String(s).normalize("NFD").replace(/[\u0300-\u036f]/g, "").trim().toLowerCase();

// "20.03.2027", "20/03/2027", "2027-03-20", "20.3.27" -> "2027-03-20"
function isoDate(v) {
  const s = String(v || "").trim();
  let m = s.match(/^(\d{4})-(\d{1,2})-(\d{1,2})/);
  if (m) return `${m[1]}-${m[2].padStart(2, "0")}-${m[3].padStart(2, "0")}`;
  m = s.match(/^(\d{1,2})[./-](\d{1,2})[./-](\d{2,4})$/);
  if (m) return `${m[3].length === 2 ? "20" + m[3] : m[3]}-${m[2].padStart(2, "0")}-${m[1].padStart(2, "0")}`;
  return null;
}
// "19:30", "19h30", "19:30:00", "19h" -> "19:30"
function hhmm(v) {
  const m = String(v || "").trim().match(/^(\d{1,2})\s*[:hH.]\s*(\d{2})?/);
  return m ? `${m[1].padStart(2, "0")}:${m[2] || "00"}` : String(v || "").trim();
}
const yes = (v) => ["oui", "x", "true", "vrai", "1", "yes"].includes(norm(v));

async function load(key, sheetId) {
  let text;
  if (sheetId) {
    const url = `https://docs.google.com/spreadsheets/d/${sheetId}/gviz/tq?tqx=out:csv&headers=1&sheet=${encodeURIComponent(TABS[key])}`;
    const res = await fetch(url);
    text = await res.text();
    if (!res.ok || text.trimStart().startsWith("<")) {
      throw new Error(`Impossible de lire l'onglet « ${TABS[key]} » du Google Sheet (HTTP ${res.status}). Vérifier le partage par lien et le nom de l'onglet.`);
    }
  } else {
    text = readFileSync(new URL(`../../sample-data/${key}.csv`, import.meta.url), "utf8");
  }
  return parse(text, { columns: (h) => h.map(norm), skip_empty_lines: true, relax_column_count: true, bom: true });
}

export default async function () {
  const sheetId = process.env.SHEET_ID;
  if (!sheetId && process.env.CI) throw new Error("SHEET_ID manquant : build refusé.");
  if (!sheetId) console.warn("⚠ SHEET_ID non défini : données d'exemple (sample-data/).");

  const [c, r, i] = await Promise.all(["concerts", "repetitions", "infos"].map((k) => load(k, sheetId)));
  const skipped = [];
  const withDate = (rows, tab) => rows.filter((x) => {
    if (!Object.values(x).some((v) => String(v).trim())) return false;
    x.date = isoDate(x.date);
    if (!x.date) skipped.push(`${tab} : « ${x.titre || x.programme || "?"} » (date illisible)`);
    return !!x.date;
  });

  const concerts = withDate(c, "Concerts").map((x) => ({
    date: x.date, heure: hhmm(x.heure), titre: x.titre, lieu: x.lieu, ville: x.ville,
    programme: x.programme, prix: x.prix, billetterie: x.billetterie, annule: yes(x.annule),
  }));
  const repetitions = withDate(r, "Répétitions").map((x) => ({
    date: x.date, debut: hhmm(x.debut), fin: hhmm(x.fin), pupitres: x.pupitres,
    programme: x.programme, lieu: x.lieu, note: x.note, annule: yes(x.annulee),
  }));
  const infos = withDate(i, "Infos").map((x) => ({ date: x.date, titre: x.titre, texte: x.texte }))
    .sort((a, b) => b.date.localeCompare(a.date));

  if (skipped.length) console.warn("⚠ Lignes ignorées :\n  " + skipped.join("\n  "));
  console.log(`✓ Google Sheet : ${concerts.length} concerts, ${repetitions.length} répétitions, ${infos.length} infos`);
  return { concerts, repetitions, infos };
}
