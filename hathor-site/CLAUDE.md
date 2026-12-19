# Site Ensemble Hathor — consignes d'édition

Site statique (Eleventy). Tout le contenu est dans `src/`. Ne jamais toucher au chiffrement ni au workflow sans demande explicite.

## Où modifier quoi
| Demande | Fichier |
|---|---|
| Ajouter / modifier / annuler un concert | `src/_data/concerts.yaml` (annuler : `annule: true`, ne pas supprimer) |
| Planning des répétitions | `src/_data/repetitions.yaml` (liste `repetitions`) |
| Info / annonce aux choristes | nouveau fichier `src/choristes/infos/AAAA-MM-JJ-titre-court.md` avec `title`, `date`, `resume` |
| Texte « À propos » | `src/apropos.md` (affiché sur la page d'accueil) |
| Nom, e-mail, réseaux sociaux | `src/_data/site.yaml` |
| Images | `src/assets/img/` (JPEG ≤ 300 Ko, largeur ≤ 1600 px) |

## Règles
- Dates toujours entre guillemets au format `"AAAA-MM-JJ"`, heures `"HH:MM"`.
- Les éléments passés sont masqués/archivés automatiquement : ne pas les supprimer.
- Tout ce qui est sous `src/choristes/` est chiffré au build (mot de passe partagé). Rien de confidentiel ailleurs.
- Vérifier avant de publier : `npm run build` doit passer sans erreur.
- Publier = commit + push sur `main` ; le site est en ligne ~1 min après.
