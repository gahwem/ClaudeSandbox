# Ensemble Hathor — site statique

Remplace le WordPress de ensemble-hathor.ch. Pas de base de données, pas de mises à jour de sécurité, hébergement gratuit (GitHub Pages).

**Back office = un Google Sheet** (« Ensemble Hathor – Gestion du site ») :
- onglet **Concerts** → agenda public (les concerts passés sont archivés automatiquement)
- onglets **Répétitions** et **Infos** → espace choristes `/choristes/`, protégé par mot de passe
- le site se reconstruit **toutes les heures** ; bouton « Publier maintenant » optionnel : `apps-script/Publier.gs`

Consignes d'édition : [CLAUDE.md](CLAUDE.md)

## Développement
```bash
npm install
npm run dev                                        # données d'exemple (sample-data/), non chiffré
SHEET_ID=… CHORISTES_PASSWORD=… npm run build       # build de production dans _site/
```

## Mise en ligne (une seule fois)
Le site est construit par GitHub Actions (à chaque modification du code et toutes les heures), puis publié **sur GitHub Pages ou sur un hébergement Infomaniak**.

**Commun aux deux**
1. Google Sheet : *Partager → Accès général → Tous les utilisateurs disposant du lien → Lecteur* (déjà fait).
2. Dépôt GitHub → *Settings → Secrets and variables → Actions → Secrets* :
   - `SHEET_ID` = l'identifiant du Sheet (entre `/d/` et `/edit` dans son adresse)
   - `CHORISTES_PASSWORD` = le mot de passe des choristes

**Option A : Infomaniak (SFTP)**
1. Manager Infomaniak → *Hébergement Web → FTP / SSH* : créer un utilisateur FTP/SSH dédié au site.
2. Créer un dossier vide pour le site, par ex. `sites/ensemble-hathor.ch`. **Ne pas réutiliser le dossier du WordPress** : tout fichier du dossier cible qui n'appartient pas au site est supprimé à chaque publication.
3. Secrets GitHub : `SFTP_HOST` (serveur indiqué par Infomaniak, ex. `xxxx.ftp.infomaniak.com`), `SFTP_USER`, `SFTP_PASSWORD`, `SFTP_PATH` (= le dossier de l'étape 2).
4. *Variables* (onglet voisin des secrets) : `DEPLOY_TARGET` = `sftp`.
5. Lancer le workflow une fois (*Actions → Site Ensemble Hathor → Run workflow*), vérifier le dossier, puis dans le Manager Infomaniak : *Sites → ensemble-hathor.ch → Dossier cible* → pointer vers le nouveau dossier. Retour au WordPress = remettre l'ancien dossier.
6. HTTPS et redirection `www` → sans `www` : gérés par `src/.htaccess` (certificat Let's Encrypt à activer dans le Manager s'il ne l'est pas).

**Option B : GitHub Pages**
1. *Settings → Pages* → Source : **GitHub Actions** ; domaine personnalisé `ensemble-hathor.ch`.
2. DNS : enregistrements `A` vers 185.199.108.153 / .109 / .110 / .111 et `CNAME www` vers `<compte>.github.io`.

Si le Sheet est illisible (partage retiré, onglet renommé), le build échoue et **l'ancienne version du site reste en ligne** : rien ne disparaît.

## Sécurité
- Pages choristes chiffrées (AES-256, StatiCrypt) : illisibles sans le mot de passe, même dans le code source.
- Le Sheet est lisible par quiconque possède son lien (qui n'apparaît nulle part sur le site). Pas de données personnelles dedans (adresses, téléphones).
- Pour changer le mot de passe : modifier le secret `CHORISTES_PASSWORD`, puis relancer le workflow.
