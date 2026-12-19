# Site Ensemble Hathor — consignes d'édition

Site statique (Eleventy). Le design reprend à l'identique l'ancien thème WordPress (couleurs, polices Poppins + Goudy Old Style, animations) : ne pas le modifier sans demande.

## Back office : Google Sheet « Ensemble Hathor – Gestion du site »
https://docs.google.com/spreadsheets/d/1RMhIYH5j_rFPT9TxbRPQ3u0DwFmc7st6h5vMF9G8Heo/edit
Onglets lus au build (`src/_data/sheets.js`) : **Concerts**, **Répétitions**, **Infos**. Ne pas renommer onglets ni en-têtes.
Agenda, planning et infos choristes se modifient dans le Sheet, pas dans le code.

## Dans le code
| Demande | Fichier |
|---|---|
| Texte « À propos » | `src/apropos.md` |
| Nom, e-mail, réseaux, lieu de répétition par défaut | `src/_data/site.yaml` |
| Logo, photos, fond (emplacements réservés tant que vides) | fichier dans `src/assets/img/` + chemin dans `images:` de `src/_data/site.yaml` |
| Mise en page / style | `src/index.njk`, `src/choristes/index.njk`, `src/assets/style.css` |
| Images | `src/assets/img/` (JPEG ≤ 300 Ko, largeur ≤ 1600 px) |

## Règles
- Tout ce qui est sous `src/choristes/` est chiffré au build (mot de passe partagé).
- `npm run build` doit passer (sans SHEET_ID : données de `sample-data/`).
- Session cloud Claude Code : lire le vrai Sheet avec `NODE_USE_ENV_PROXY=1 NODE_EXTRA_CA_CERTS=/root/.ccr/ca-bundle.crt SHEET_ID=1RMhIYH5j_rFPT9TxbRPQ3u0DwFmc7st6h5vMF9G8Heo npm run build`.
- Publier = commit + push sur `main`.
