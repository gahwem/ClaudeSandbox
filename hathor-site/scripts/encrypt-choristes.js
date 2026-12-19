// Chiffre toutes les pages de _site/choristes avec un mot de passe partagé (StatiCrypt, AES-256).
// Mot de passe : variable d'environnement CHORISTES_PASSWORD (secret GitHub en production).
import { execFileSync } from "node:child_process";
import { existsSync, rmSync, cpSync } from "node:fs";

const SALT = "05ae2e1871cd896359ba1aa641e1f546"; // pas secret ; fixe pour que "Se souvenir de moi" survive aux mises à jour
const dir = "_site/choristes";
const pwd = process.env.CHORISTES_PASSWORD;

if (!existsSync(dir)) process.exit(0);
if (!pwd) {
  if (process.env.CI) {
    console.error("CHORISTES_PASSWORD manquant : build refusé pour ne pas publier l'espace choristes en clair.");
    process.exit(1);
  }
  console.warn("⚠ CHORISTES_PASSWORD non défini : espace choristes NON chiffré (OK en local uniquement).");
  process.exit(0);
}

execFileSync("npx", [
  "staticrypt", dir, "-r", "-d", "_site/.enc", "--config", "false", "--short",
  "-s", SALT, "--remember", "90",
  "--template-title", "Espace choristes – Ensemble Hathor",
  "--template-instructions", "Espace réservé aux choristes. Le mot de passe vous a été communiqué par le comité.",
  "--template-placeholder", "Mot de passe",
  "--template-button", "Entrer",
  "--template-remember", "Se souvenir de moi",
  "--template-error", "Mot de passe incorrect",
  "--template-color-primary", "#8a5a1f",
  "--template-color-secondary", "#f6f1e7",
], { stdio: "inherit", env: { ...process.env, STATICRYPT_PASSWORD: pwd } });

rmSync(dir, { recursive: true });
cpSync("_site/.enc/choristes", dir, { recursive: true });
rmSync("_site/.enc", { recursive: true });
console.log("✓ Espace choristes chiffré");
