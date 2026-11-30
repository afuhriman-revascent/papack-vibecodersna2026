# PA Pack

A prior-authorization desk for a freestanding imaging center. Paste a fax or receive a PDF print job, then read a line-cited checklist and print a gap request or a payer packet.

## Key metadata

| Item | Value |
| --- | --- |
| Repository | [afuhriman-revascent/papack-vibecodersna2026](https://github.com/afuhriman-revascent/papack-vibecodersna2026) |
| Application identifier | `papack-vibecodersna2026` |
| Version | Angular package `0.0.0`. The .NET projects do not set `Version`. |

## Architecture

nginx on port 8080 is the only public port. The browser talks to the Angular app and to `/api`. The API key stays on the API container.

```
Browser
  |
  +-- nginx :8080
        |-- /        Angular (Material)
        |-- /api     ASP.NET Core
                        |-- rules/*.json
                        |-- samples/*
                        |-- data/prints
                        |-- hackathon.siim.org   (optional prior studies)
                        |-- api.typesafe.ai      (optional clinical judgment)
Office PDF printer
  |
  +-- PaPack.Agent watches a folder
        |
        +-- POST /api/intake
```

The verdict comes from the rule files. TypeSafe is called only when a clinical criterion already has a quoted line and is marked `semantic`. A missing line stays missing.

The desk is a linear Material stepper: Fax, Gaps, Ask, Citations, Packet. The bar at the bottom is the next action. `/loop` is the two-lane problem page. `/gap` and `/packet` are the printable pages.

## Project structure

```
.
├── compose.yaml
├── deploy/nginx.conf
├── rules/
├── samples/
├── src/Api/            ASP.NET Core evaluation API
├── src/Agent/          PDF print-job watcher
├── src/Web/            Angular Material desk
├── src/Api.Tests/
├── AGENTS.md           SIIM server contract
└── .env.example
```

| Path | Role |
| --- | --- |
| `rules/low-back-004.json` | Demo lumbar MRI rule cited by the desk. |
| `rules/screening-mammo.json` | Demo screening rule that can return Auth not required. |
| `rules/ct-head.json` | Demo CT head rule that can return Auth required. |
| `samples/rowe-lumbar.txt` | Messy fax used by the five-minute demo. |
| `samples/rowe-lumbar.pdf` | Same fax as a text-layer PDF for the print agent. |
| `samples/screening-mammo.txt` | Second sample, not part of the five-minute script. |
| `samples/ct-head.txt` | Used by the Auth required test. |
| `src/Api/Evaluation/ReferralEngine.cs` | Matches a CPT to a rule and records a line citation for each criterion. |
| `src/Api/Program.cs` | HTTP routes. |
| `src/Web/src/app/desk.html` | Five-step desk. Sample cards, checklist, gap letter, citations, packet. |
| `src/Web/src/app/loop.html` | Problem page: today's denial loop beside the same-day path. |
| `src/Web/src/styles.scss` | Material theme, local Roboto and Material Icons, cards, and the step bar. |

## Prerequisites

- Docker, for `docker compose up`
- For local builds without Docker: .NET 10 SDK and Node.js with npm

## Configuration

Copy the example and fill in the values. `.env` is gitignored.

```bash
cp .env.example .env
```

| Variable | Used by | Controls |
| --- | --- | --- |
| `SIIM_API_KEY` | API | `apikey` header for `https://hackathon.siim.org`. Prior studies are unavailable when this is empty. |
| `TYPESAFE_API_KEY` | API | Bearer token for `POST https://api.typesafe.ai/v1/systemone`. Semantic rows stay `not configured` when this is empty. The Rowe checklist does not need it. |
| `INTAKE_TOKEN` | API and agent | Shared secret in the `X-Intake-Token` header. Compose defaults it to `demo-intake` when unset. |
| `Paths__Rules`, `Paths__Samples`, `Paths__Data` | API | Directories for rule JSON, sample faxes, and saved prints. Compose sets these to `/rules`, `/samples`, and `/data`. |
| `WATCH_PATH` | Agent | Folder the PDF printer writes to. Compose mounts `./data/inbox`. |
| `INTAKE_URL` | Agent | Imaging-center intake URL. Compose uses `http://api:8080/api/intake`. |
| `OFFICE_NAME` | Agent | Name shown on a print delivery. Compose sets `Rowe Orthopedics`. |

Event keys start with `siimrsna_` and stop working on Dec 2, 2026 at 6:00 PM US Central. Do not commit a key. `AGENTS.md` is the full SIIM call contract.

## External services

| Service | URL | When | Client |
| --- | --- | --- | --- |
| SIIM FHIR | `https://hackathon.siim.org/fhir/Patient/{id}` and `ImagingStudy?patient=Patient/{id}&_count=5` | Desk button "Prior studies" | `SiimClient`, header `apikey`, at most 4 calls in flight |
| TypeSafe System One | `POST https://api.typesafe.ai/v1/systemone` | A semantic criterion has a quoted fax line | `TypeSafeJudge`, `Authorization: Bearer` |

No other host is called. The hackathon server has no referral or coverage resources, so faxes are not loaded from it.

## HTTP API

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/health` | Liveness. |
| `GET` | `/api/samples` | Demo fax buttons. |
| `GET` | `/api/samples/{id}` | Fax text for one sample. |
| `GET` | `/api/rules/{id}` | Raw rule JSON, for example `LOW-BACK-004`. |
| `POST` | `/api/evaluations` | Body `{ text, source, officeName, patientId }`. Returns the verdict, checklist, and cited rows. |
| `POST` | `/api/extract` | Multipart PDF from the desk. Returns `{ text }`, or asks the user to paste when the file has no text layer. |
| `POST` | `/api/intake` | Multipart PDF from the print agent. Requires `X-Intake-Token`. |
| `GET` | `/api/deliveries` | Recent print deliveries. |
| `POST` | `/api/prints/gap` or `/api/prints/packet` | Stores an HTML copy of the current trace under the data directory. |
| `GET` | `/api/prior-studies?patient={id}` | One patient's imaging studies from the hackathon server. |

The Angular routes are `/loop`, `/desk`, `/gap`, and `/packet`.

Regenerate the demo PDF from the text fax:

```bash
dotnet run --project src/Api -- write-sample
```

## Background work

`PaPack.Agent` polls `WATCH_PATH` every two seconds. Each new `.pdf` is posted once to intake. A file that fails to send is tried again. The agent does not read rules and does not call TypeSafe.

## Deployment

```bash
docker compose up --build
```

Open `http://localhost:8080`. The API listens on port 8080 inside the Docker network. nginx publishes host port 8080.

Saved print HTML is in the `papack-data` volume at `/data/prints`. Drop `samples/rowe-lumbar.pdf` into `data/inbox` to exercise the agent.

A Cloudflare Quick Tunnel publishes that local port while Compose is running. The address changes each time the tunnel starts, and it stops when `cloudflared` stops.

```bash
cloudflared tunnel --url http://localhost:8080
```

A named tunnel on a domain you already use with Cloudflare keeps a stable hostname. Cloudflare Pages and Workers Free do not run this API.

## Development notes

Rule files decide the verdict. A rule has an id, CPT codes, an `outcome` of `auth-required` or `auth-not-required`, and criteria. Each criterion has a sentence, a regex `extract`, and a `missing` status of `blocking` or `unknown`. Payer logic does not live in C# conditionals.

`ReferralEngine.StatusFor` ignores a model result when the fax has no matching span. Tests in `src/Api.Tests/ReferralEngineTests.cs` cover the Rowe checklist, that override, screening mammography, CT head, an unknown CPT, and the PDF round trip.

```bash
dotnet test PaPack.slnx
```

The UI uses Angular Material only, plus the CDK package Material requires. Screens are standalone components with signals. Fonts are the Roboto and Material Icons files in `src/Web/public/fonts`. The theme is declared in `src/Web/src/styles.scss`. There is no prebuilt theme stylesheet.

The SIIM limits in `AGENTS.md` and `.cursor/rules/siim-hackathon-api.mdc` still apply to any new hackathon call: page results, do not crawl, and do not upload real patient data. Prints are stored locally and are not posted back to the hackathon server.
