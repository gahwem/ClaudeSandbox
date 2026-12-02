# Entretiens annuels

Application web pour organiser les entretiens annuels : chaque collaborateur fait son **autoévaluation**, son manager remplit **la même évaluation** de son côté, puis un **mode réunion** met les deux regards côte à côte et guide la discussion avec des questions ouvertes.

Stack : **Vue 3 + TypeScript + Vite** (frontend), **ASP.NET Core 10 minimal API + EF Core** (backend), connexion **Active Directory** (Windows intégrée ou Entra ID), annuaire synchronisé par **LDAP**.

![Mode réunion](docs/meeting.png)

## Déroulé d'un entretien

| Étape | Qui | Ce qui se passe |
|---|---|---|
| 1. Autoévaluation | Collaborateur | Objectifs de l'année, compétences, conditions de travail, bilan et envies d'évolution, appréciation globale. Enregistrement automatique, puis soumission. |
| 2. Évaluation du manager | Manager | Les mêmes questions, formulées pour le manager (« La qualité du travail de Luca »). |
| 3. Entretien (mode réunion) | Manager (le collaborateur suit en direct) | Démarre quand les deux évaluations sont soumises. 7 étapes guidées, avec notes, appréciation retenue et objectifs de l'année suivante. |
| 4. Signatures | Les deux | Le collaborateur relit la synthèse, peut ajouter un commentaire, puis signe. |

**Aucun des deux ne voit les réponses de l'autre avant le début de l'entretien.** Ainsi, chacun donne d'abord son propre regard.

### Le mode réunion

- **Ouverture** : quelques questions pour installer la discussion.
- **Objectifs de l'année**, **Compétences**, **Conditions de travail**, **Bilan et développement** : pour chaque question, les deux appréciations sont placées sur la même échelle (C = collaborateur, M = manager). L'écart est calculé :
  - *écart important* (2 crans ou plus), *léger écart*, *aligné* ;
  - *point d'attention* : note basse sur le bien-être, ou note minimale ailleurs, même sans écart.

  Les écarts importants sont présentés en premier. Les **questions ouvertes** dépendent du sens de l'écart. Quand le collaborateur se voit plus haut : « Quels exemples concrets appuient votre appréciation ? », « Y a-t-il des réalisations qui n'ont pas été visibles pour le manager ? ». Quand il se voit plus bas : « Qu'est-ce qui vous fait douter sur ce point ? ». Chaque question du formulaire ajoute ses propres pistes. Les questions peuvent être cochées au fil de la discussion.
- **Objectifs N+1** : saisis pendant l'entretien. Ils deviennent automatiquement les objectifs évalués lors de la campagne suivante.
- **Conclusion** : appréciation globale convenue et synthèse, puis clôture.

Les règles sont déterministes (pas d'IA) : `backend/AnnualReview.Api/Domain/MeetingGuide.cs`. Le questionnaire est dans `Domain/ReviewTemplate.cs`.

### Rôles

| Rôle | D'où il vient | Ce qu'il voit |
|---|---|---|
| Collaborateur | tout compte AD actif ayant un manager | son entretien |
| Manager | attribut AD `manager` de ses collaborateurs | les entretiens de ses collaborateurs directs |
| RH | membre (même indirect) du groupe AD `Directory:Ldap:HrGroupDn` | campagnes, avancement de tous les entretiens, contenu **seulement une fois l'entretien terminé**. Peut rouvrir une évaluation ou un entretien. |

Toutes les règles d'accès sont regroupées dans `Domain/ReviewAccess.cs` et testées.

## Lancer en démo

Prérequis : .NET 10 SDK, Node.js 20+.

```bash
./run.sh
# puis ouvrir http://127.0.0.1:5090
```

En développement, la connexion se fait sans mot de passe : on choisit une personne de l'annuaire fictif (`Directory/demo-directory.json`). Une campagne est pré-remplie avec des entretiens à tous les stades :

- **Marc Favre** (manager) : l'entretien de Luca est prêt à démarrer, et l'évaluation d'Alice est à terminer ;
- **Luca Gerber** : suit son entretien en direct une fois que Marc l'a démarré ;
- **Thomas Bonvin** : autoévaluation en cours ;
- **Karim Perrin** : entretien terminé, sa signature est attendue ;
- **Nadia Berset** : RH.

Pour remettre la démo à zéro, supprimez `backend/AnnualReview.Api/data/`.

Développement avec rechargement à chaud :

```bash
cd backend/AnnualReview.Api && dotnet run       # API sur http://127.0.0.1:5090
cd frontend && npm install && npm run dev        # UI sur http://127.0.0.1:5174 (proxy /api)
```

Tests (règles du guide, droits d'accès, parcours complet via l'API) :

```bash
cd backend && dotnet test
```

## Mise en production

La configuration se fait dans `appsettings.json` ou par variables d'environnement (`Auth__Mode=Windows`, etc.).

### Connexion (`Auth:Mode`)

- **`Windows`** (valeur par défaut hors développement) : authentification Windows intégrée (Kerberos/NTLM). Sur un poste du domaine, il n'y a pas d'écran de connexion. À héberger sur IIS ou sur Kestrel avec un SPN HTTP pour le compte de service, et à ajouter dans la zone intranet des navigateurs.
- **`Oidc`** : Microsoft Entra ID, pour les comptes AD synchronisés vers Entra. Il faut renseigner `Auth:Oidc:Authority`, `ClientId` et `ClientSecret` (ce dernier via un secret, jamais dans le fichier). Le compte est rapproché par e-mail, puis par identifiant.
- **`Dev`** : sélecteur de démonstration. Il est refusé en dehors de l'environnement Development, sauf si `Auth:AllowDevLogin=true`.

### Annuaire (`Directory:Source`)

- **`Ldap`** : lecture d'AD (`sAMAccountName`, `displayName`, `mail`, `title`, `department`, `manager`) au démarrage puis toutes les `SyncIntervalHours` heures, ou à la demande depuis l'écran RH. Les comptes désactivés ou disparus sont marqués inactifs mais jamais supprimés. Sans `BindUser`, la connexion LDAP utilise le compte de service de l'application. Le mot de passe éventuel passe par `Directory__Ldap__BindPassword` ou un coffre de secrets.
- **`Demo`** : le fichier JSON fictif.

### Base de données

SQLite par défaut (`App:DataDir`), avec création automatique du schéma. Pour SQL Server, remplacez `UseSqlite` par `UseSqlServer` dans `Program.cs` et passez à des migrations EF Core.

## Ce qui a été vérifié, et ce qui ne l'a pas été

Vérifié :
- tests backend : guide de discussion, droits d'accès, normalisation des comptes, et un parcours complet par l'API (autoévaluation, évaluation manager, entretien, clôture, signatures, refus d'accès, protection CSRF) ;
- parcours dans Chromium en mode démo : connexions, enregistrement automatique, démarrage et conduite de l'entretien, suivi en lecture seule par le collaborateur, refus de clôture incomplète, signatures, écran RH.

**Pas vérifié** (aucun AD ni Entra disponible dans l'environnement de développement) : l'authentification Windows, la connexion Entra ID et la lecture LDAP réelle. Le code compile et suit les API standard d'ASP.NET Core et de `System.DirectoryServices.Protocols`, mais il doit être testé sur l'infrastructure réelle.

Le choix de la stack reprend celle du prototype voisin de ce dépôt (Vue 3 + .NET). Elle n'a pas été comparée au code de pilotage.cdi.ch, qui n'était pas accessible : à aligner si les versions ou bibliothèques diffèrent (Vuetify, Pinia, autre ORM…).

## Pistes

- Notifications par e-mail (ouverture de campagne, rappels avant échéance, entretien prêt) ;
- vue N+2 (le manager du manager voit l'avancement de son périmètre) ;
- export PDF côté serveur et archivage dans le dossier du collaborateur ;
- questionnaires différents par population (managers, apprentis…) ;
- point intermédiaire sur les objectifs à 6 mois.
