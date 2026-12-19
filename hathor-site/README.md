# Ensemble Hathor — site statique

Remplace le WordPress de ensemble-hathor.ch. Pas de base de données, pas de mises à jour de sécurité, hébergement gratuit (GitHub Pages).

- **Agenda des concerts** : `src/_data/concerts.yaml`
- **Espace choristes** (`/choristes/`, protégé par mot de passe) : planning dans `src/_data/repetitions.yaml`, infos dans `src/choristes/infos/`
- Consignes d'édition : [CLAUDE.md](CLAUDE.md)

## Développement
```bash
npm install
npm run dev                                  # http://localhost:8080 (espace choristes non chiffré)
CHORISTES_PASSWORD=xxx npm run build         # build de production dans _site/
```

## Mise en ligne (une seule fois)
1. Dépôt GitHub → *Settings → Secrets and variables → Actions* → secret `CHORISTES_PASSWORD`.
2. *Settings → Pages* → Source : **GitHub Actions** ; domaine personnalisé `ensemble-hathor.ch`.
3. Chez le registrar : enregistrements `A` vers 185.199.108.153 / .109 / .110 / .111 et `CNAME www` vers `<compte>.github.io`.

## Espace choristes : sécurité
Les pages sont chiffrées (AES-256, StatiCrypt) : sans le mot de passe, le contenu est illisible, même dans le code source. Mot de passe unique et partagé : pour le changer, modifier le secret puis relancer le workflow. Convient pour plannings et infos internes, pas pour des données sensibles (adresses, téléphones des membres).
