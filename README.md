# PracticeMate

> Ce dépôt contient aussi [`yearly-reviews/`](yearly-reviews/README.md) : application d'entretiens annuels (Vue 3 + .NET 10, connexion AD).

A virtual administrative assistant for GP practices. It runs on the practice's own computer, works **alongside** the existing practice system rather than replacing it, and only ever sends **de-identified** text to an AI API.

Prototype status: everything below works end to end with the built-in offline demo provider and synthetic data. See [What has and has not been verified](#what-has-and-has-not-been-verified).

![Inbox triage with the 'what the AI saw' panel](docs/inbox-triage.png)

More screens: [today](docs/dashboard.png) · [letter](docs/letter.png) · [privacy](docs/privacy.png)

## What it does

| Screen | Purpose |
|---|---|
| **Today** | Messages to triage, urgent flags, open tasks, today's appointments, privacy counters. |
| **Inbox** | Incoming e-mails, web forms, phone notes and letters. One click sorts a message (category, urgency, needs a clinician?), summarises it, proposes the next step and follow-up tasks, and drafts a reply for staff to edit. |
| **Tasks** | Simple to-do / in progress / done board. Tasks suggested during triage are added only when staff accept them. |
| **Letters** | Referral cover letters, recalls, results, missed appointments, confirmations. The AI writes with placeholders; names, addresses and dates of birth are filled in locally. |
| **Assistant** | Free chat for wording, summaries and checklists, with the same privacy pipeline. |
| **Patients** | Read-only copy of the practice system's patient list and appointments. |
| **Privacy** | Try the anonymiser live, and an audit log of every AI request showing exactly what left the computer. |
| **Settings** | Practice name, AI provider, API key, date masking, practice-system connection. |

Nothing is ever sent automatically to patients and nothing is written back to the practice system: the assistant produces drafts and suggestions that staff copy over.

## Run it

Requirements: .NET 10 SDK, Node.js 20+.

```bash
./run.sh
# then open http://127.0.0.1:5080
```

`run.sh` builds the Vue app into the backend's `wwwroot` and starts one local server. The first start creates a SQLite database with synthetic demo data in `backend/PracticeMate.Api/data/` (delete that folder to reset).

For development with hot reload, use two terminals:

```bash
cd backend/PracticeMate.Api && dotnet run     # API on http://127.0.0.1:5080
cd frontend && npm install && npm run dev      # UI on http://127.0.0.1:5173 (proxies /api)
```

Tests: `cd backend && dotnet test`

### Using a real model

The app starts with the **offline demo provider**: a small rule engine, no AI and no network, so every screen can be tried safely. To get real answers, open *Settings*, choose **Claude API**, paste an API key and press *Test saved provider*. The key is encrypted at rest (ASP.NET Data Protection, key ring in the local data folder) and never returned to the browser. Alternatively set `ANTHROPIC_API_KEY` for the server process. The default model is `claude-opus-5-5`; it can be changed in Settings.

## How the privacy pipeline works

Every AI feature goes through one class, `PrivacyGateway`. There is no other code path to a provider.

```
raw text ──► 1 anonymise ──► 2 leak check ──► 3 provider ──► 4 re-identify ──► staff
 (local)       (local)       (local, blocks)   (remote)        (local)
                    └────────────── 5 audit log (local) ──────────────┘
```

1. **Anonymise** (`Privacy/Anonymizer.cs`). Deterministic, no model involved.
   - *Known people:* every patient and staff member in the local mirror is recognised by full name anywhere in the text (accent-insensitive, `Müller` = `Mueller`, `Last, First`). People in focus are also matched by first or last name alone.
   - *Patterns:* e-mail, URL, phone, IBAN, Swiss AHV numbers, NHS numbers (checksum), labelled IDs, street addresses (DE/EN/FR/IT forms), postcodes, dates of birth and historical dates.
   - *Unknown people:* titles (`Mrs Meier`), self-introductions, sign-offs, relatives (`my daughter Ruth`) and a first-name lexicon. A name found once is masked everywhere.
   - Each value gets a stable placeholder such as `[PATIENT_1]`, `[PHONE_2]`, `[DATE_1]`.
2. **Leak check.** An independent pass looks for the surname, e-mail, phone, ID and date of birth of everyone involved, and re-runs detection on the outbound text. Any hit **blocks** the request; nothing is sent and the block is logged.
3. **Provider.** Receives only the placeholder text. The prompt tells the model to copy placeholders verbatim.
4. **Re-identify.** Placeholders in the answer are replaced with the real values locally. The model may also use placeholders for values it never saw, e.g. `[PATIENT_1_ADDRESS]` in a letter header.
5. **Audit.** Each request is stored with the exact outbound text, the answer, counts per identifier type, provider and model. The placeholder-to-value table is never stored.

Independently of the AI, `RedFlagDetector` scans every incoming message with fixed local rules (chest pain, breathing difficulty, self-harm, …). A flagged message is shown as a possible emergency immediately and is always treated as urgent, whatever the model says.

### Limits you should know about

- This is **rule-based pseudonymisation, not guaranteed anonymisation**. An unusual name with no title or context, or indirect identifiers (rare condition, employer, job title, free-text circumstances), can remain. The clinical and administrative content itself is sent, because the assistant needs it.
- Recent dates (appointments) are kept by default so replies can refer to them; *Settings → Mask all dates* turns that off.
- Age is shared only as a ten-year band; the next appointment (day, time, type) is shared for triage.
- Whether de-identified text may be sent to a given provider is a legal and contractual question for the practice (data-processing agreement, data location, professional secrecy). This prototype does not answer it.
- The app listens on `127.0.0.1` only and has **no login**. Anyone with access to the computer's browser can use it.

## Working with the practice system

The practice system stays the source of truth. `Pms/PracticeSystemConnector.cs` defines a read-only interface:

```csharp
public interface IPracticeSystemConnector
{
    string Name { get; }
    Task<PmsSnapshot> ReadSnapshotAsync(CancellationToken ct);   // patients, staff, appointments
}
```

The prototype ships `DemoFileConnector`, which reads `DemoPracticeSystem/export.json` (invented patients). To connect a real system, implement the interface against its FHIR API, HL7 feed or scheduled export and swap the registration in `Program.cs`. The snapshot is copied into the local mirror by `PmsSyncService` at start-up and on demand.

## Project layout

```
backend/
  PracticeMate.Api/
    Program.cs            wiring, localhost binding, error mapping, static files
    Privacy/              Anonymizer, PrivacyGateway, RedFlagDetector, name lexicon
    Ai/                   provider interface, Claude provider (official SDK), offline demo provider, prompts
    Pms/                  practice-system connector interface, demo connector, sync
    Endpoints/            inbox, tasks, letters, assistant, patients, privacy, settings, dashboard
    Data/                 EF Core (SQLite) entities, settings, demo seed
  PracticeMate.Tests/     anonymiser tests
frontend/
  src/views/              one Vue component per screen
  src/components/         PrivacyPanel ("what the AI saw"), TokenText, PatientPicker
  src/api.ts              typed API client
```

## What has and has not been verified

Verified in this prototype:

- 27 unit tests on the anonymiser (masking, round trip, leak check, false-positive guards).
- A scripted browser run through every screen with the offline demo provider: triage, accepting a task, draft letter, chat, patient lookup, privacy playground, audit log, settings.
- The Claude provider against a local stub of the Messages API: request shape (model, system, structured-output schema, effort), response parsing, re-identification, and that the payload on the wire contained none of the seeded identifiers.

Not verified:

- A call to the real Claude API (no key was available). Model output quality, refusals and latency are therefore untested.
- Any real practice system, real mailbox, or real patient data.
- Anonymiser recall on real-world text. It needs measuring on a labelled sample before use with real data.

## Sensible next steps

1. Measure the anonymiser on real (consented or synthetic-but-realistic) messages in the practice's languages, and add locale-specific name lists.
2. User accounts, roles and an access log.
3. A real connector for the target practice system, and mailbox ingestion (IMAP / Microsoft Graph).
4. Optional on-premise model as a third provider for practices that want nothing to leave the building.
5. German / French / Italian user interface.
