<script setup lang="ts">
import { session } from '../store'
</script>

<template>
  <div class="login-page">
    <div class="login-card card stack">
      <h1>Accès impossible</h1>
      <p v-if="session.accessError">{{ session.accessError }}</p>
      <p v-else>
        Votre compte Windows n'a pas pu être reconnu. Vérifiez que vous êtes connecté au réseau de l'entreprise et que le site est
        dans la zone intranet de votre navigateur.
      </p>
      <p class="muted small">Si le problème persiste, contactez le support informatique ou les ressources humaines.</p>
      <div><a class="btn" href="/">Réessayer</a></div>
    </div>
  </div>
</template>
