import yaml from "js-yaml";

const TZ = "Europe/Zurich";
const today = () => new Intl.DateTimeFormat("sv-SE", { timeZone: TZ }).format(new Date()); // YYYY-MM-DD
const iso = (s) => (s instanceof Date ? s.toISOString() : String(s)).slice(0, 10);
const toDate = (s) => new Date(iso(s) + "T12:00:00Z");

export default function (cfg) {
  // YAML sans conversion automatique des dates (elles restent des chaînes "AAAA-MM-JJ")
  cfg.addDataExtension("yaml,yml", (c) => yaml.load(c, { schema: yaml.JSON_SCHEMA }));
  cfg.addPassthroughCopy("src/assets");
  cfg.addPassthroughCopy({ "src/CNAME": "CNAME", "src/.htaccess": ".htaccess" });

  cfg.addFilter("upcoming", (list = []) =>
    list.filter((e) => String(e.date) >= today()).sort((a, b) => String(a.date + (a.heure||"")).localeCompare(b.date + (b.heure||""))));
  cfg.addFilter("past", (list = []) =>
    list.filter((e) => String(e.date) < today()).sort((a, b) => String(b.date).localeCompare(a.date)));
  cfg.addFilter("dateLong", (s) =>
    new Intl.DateTimeFormat("fr-CH", { weekday: "long", day: "numeric", month: "long", year: "numeric", timeZone: "UTC" }).format(toDate(s)));
  cfg.addFilter("dateShort", (s) =>
    new Intl.DateTimeFormat("fr-CH", { weekday: "short", day: "numeric", month: "short", timeZone: "UTC" }).format(toDate(s)));
  cfg.addFilter("dateFull", (s) =>
    new Intl.DateTimeFormat("fr-CH", { day: "numeric", month: "long", year: "numeric", timeZone: "UTC" }).format(toDate(s)));
  cfg.addFilter("heureH", (s) => String(s || "").replace(":", "h"));
  cfg.addFilter("day", (s) => toDate(s).getUTCDate());
  cfg.addFilter("monthShort", (s) =>
    new Intl.DateTimeFormat("fr-CH", { month: "short", timeZone: "UTC" }).format(toDate(s)).replace(".", ""));
  cfg.addFilter("year", (s) => iso(s).slice(0, 4));
  cfg.addFilter("limit", (a = [], n) => a.slice(0, n));
  cfg.addFilter("md", (s) => s ? mdInline(String(s)) : "");


  return { dir: { input: "src", output: "_site" }, markdownTemplateEngine: "njk" };
}

// Mini Markdown en ligne pour les champs YAML (gras, italique, liens)
function mdInline(s) {
  return s.replace(/&/g, "&amp;").replace(/</g, "&lt;")
    .replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>")
    .replace(/\*(.+?)\*/g, "<em>$1</em>")
    .replace(/\[(.+?)\]\((.+?)\)/g, '<a href="$2">$1</a>')
    .replace(/\n/g, "<br>");
}
