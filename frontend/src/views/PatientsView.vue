<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { api, errorText, fmtDate, fmtDateTime, type Patient, type PatientDetail, type PmsStatus } from '../api'

const route = useRoute()
const router = useRouter()

const patients = ref<Patient[]>([])
const detail = ref<PatientDetail | null>(null)
const status = ref<PmsStatus | null>(null)
const q = ref('')
const error = ref('')
const syncing = ref(false)
const syncNote = ref('')

async function load() {
  try {
    ;[patients.value, status.value] = await Promise.all([api.patients(q.value), api.pmsStatus()])
  } catch (e) { error.value = errorText(e) }
}
async function open(id: number) {
  try { detail.value = await api.patient(id) } catch (e) { error.value = errorText(e) }
}

onMounted(async () => {
  await load()
  if (route.params.id) await open(Number(route.params.id))
})
watch(() => route.params.id, (id) => { if (id) open(Number(id)); else detail.value = null })

let timer: number | undefined
watch(q, () => { clearTimeout(timer); timer = window.setTimeout(load, 200) })

async function sync() {
  syncing.value = true
  syncNote.value = ''
  try {
    const r = await api.pmsSync()
    syncNote.value = `Read ${r.patients} patients and ${r.appointments} appointments.`
    await load()
    if (detail.value) await open(detail.value.id)
  } catch (e) { error.value = errorText(e) } finally { syncing.value = false }
}
</script>

<template>
  <div class="page">
    <div class="page-head">
      <div>
        <h1>Patients</h1>
        <p>A read-only copy from the practice system, used to recognise people in messages and to fill in letters. Changes are always made in the practice system.</p>
      </div>
    </div>

    <div v-if="error" class="banner danger">{{ error }}</div>

    <div class="banner info" v-if="status">
      <div class="grow">
        <strong>{{ status.connector }}</strong> · {{ status.patients }} patients, {{ status.appointments }} appointments ·
        last read {{ status.lastSync ? fmtDateTime(status.lastSync) : 'never' }}
        <span v-if="syncNote"> · {{ syncNote }}</span>
      </div>
      <button class="btn sm" :disabled="syncing" @click="sync"><span v-if="syncing" class="spinner" />Read again</button>
    </div>

    <div class="split" style="grid-template-columns: minmax(0, 1fr) 420px">
      <div class="card flush">
        <div class="card-head">
          <input type="search" v-model="q" placeholder="Search by name, date of birth or record number" aria-label="Search patients" />
        </div>
        <table v-if="patients.length">
          <thead><tr><th>Name</th><th>Born</th><th>Record</th><th>Registered with</th></tr></thead>
          <tbody>
            <tr v-for="p in patients" :key="p.id" class="clickable" :class="{ selected: detail?.id === p.id }" @click="router.push(`/patients/${p.id}`)">
              <td><strong>{{ p.lastName }}</strong>, {{ p.firstName }}</td>
              <td class="num nowrap">{{ fmtDate(p.dateOfBirth) }} <span class="muted">({{ p.age }})</span></td>
              <td class="num">{{ p.externalId }}</td>
              <td>{{ p.registeredGp }}</td>
            </tr>
          </tbody>
        </table>
        <div v-else class="empty">No patient matches “{{ q }}”.</div>
      </div>

      <div v-if="detail" class="stack">
        <div class="card stack">
          <div class="spread">
            <h2>{{ detail.name }}</h2>
            <RouterLink class="btn sm" :to="{ path: '/letters', query: { patient: detail.id } }">Write letter</RouterLink>
          </div>
          <dl class="kv small">
            <dt>Record</dt><dd>{{ detail.externalId }}</dd>
            <dt>Born</dt><dd>{{ fmtDate(detail.dateOfBirth) }} ({{ detail.age }}, {{ detail.sex }})</dd>
            <dt>Address</dt><dd>{{ detail.address }}</dd>
            <dt>Phone</dt><dd>{{ detail.phone || '–' }}</dd>
            <dt>E-mail</dt><dd>{{ detail.email || '–' }}</dd>
            <dt>Insurance no.</dt><dd>{{ detail.nationalId }}</dd>
            <dt>Registered with</dt><dd>{{ detail.registeredGp }}</dd>
          </dl>
        </div>

        <div class="card flush">
          <div class="card-head"><h2>Appointments</h2></div>
          <table v-if="detail.appointments.length" class="small">
            <tbody>
              <tr v-for="a in detail.appointments" :key="a.id">
                <td class="nowrap num">{{ fmtDateTime(a.start) }}</td>
                <td>{{ a.type }}<div class="muted">{{ a.clinician }}</div></td>
                <td><span class="chip" :class="{ soon: a.status !== 'Booked' }">{{ a.status }}</span></td>
              </tr>
            </tbody>
          </table>
          <div v-else class="empty small">No appointments on record.</div>
        </div>

        <div class="card flush" v-if="detail.messages.length || detail.tasks.length || detail.letters.length">
          <div class="card-head"><h2>In PracticeMate</h2></div>
          <RouterLink v-for="m in detail.messages" :key="'m' + m.id" :to="`/inbox/${m.id}`" class="list-item small">
            <span class="chip">message</span> {{ m.subject }} <span class="muted">· {{ fmtDateTime(m.receivedAt) }}</span>
          </RouterLink>
          <RouterLink v-for="t in detail.tasks" :key="'t' + t.id" to="/tasks" class="list-item small">
            <span class="chip">task</span> {{ t.title }} <span class="muted">· {{ t.status }}</span>
          </RouterLink>
          <RouterLink v-for="l in detail.letters" :key="'l' + l.id" :to="`/letters/${l.id}`" class="list-item small">
            <span class="chip">letter</span> {{ l.title }}
          </RouterLink>
        </div>
      </div>
      <div v-else class="card empty">Select a patient to see the details held on this computer.</div>
    </div>
  </div>
</template>
