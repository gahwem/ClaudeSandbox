/**
 * Bouton « Site web → Publier maintenant » dans le Google Sheet (optionnel).
 * Sans lui, le site reprend les modifications automatiquement toutes les heures.
 *
 * Installation (une fois) :
 * 1. Dans le Sheet : Extensions → Apps Script, coller ce fichier, enregistrer.
 * 2. Paramètres du projet (⚙) → Propriétés du script → ajouter :
 *      GITHUB_TOKEN = jeton GitHub « fine-grained » limité au dépôt du site, permission Actions : Read and write
 *      GITHUB_REPO  = compte/depot  (ex. gahwem/ClaudeSandbox)
 * 3. Recharger le Sheet : le menu « Site web » apparaît. Autoriser le script au premier clic.
 */
function onOpen() {
  SpreadsheetApp.getUi().createMenu('Site web').addItem('Publier maintenant', 'publier').addToUi();
}

function publier() {
  const p = PropertiesService.getScriptProperties();
  const res = UrlFetchApp.fetch(
    'https://api.github.com/repos/' + p.getProperty('GITHUB_REPO') + '/actions/workflows/hathor-site.yml/dispatches', {
      method: 'post',
      contentType: 'application/json',
      headers: { Authorization: 'Bearer ' + p.getProperty('GITHUB_TOKEN'), Accept: 'application/vnd.github+json' },
      payload: JSON.stringify({ ref: 'main' }),
      muteHttpExceptions: true,
    });
  const ok = res.getResponseCode() === 204;
  SpreadsheetApp.getUi().alert(ok
    ? 'Publication lancée : le site sera à jour dans 1 à 2 minutes.'
    : 'Échec de la publication (' + res.getResponseCode() + ') : ' + res.getContentText());
}
