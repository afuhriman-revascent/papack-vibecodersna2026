# PA Pack

A prior-authorization desk for a freestanding imaging center and the office that ordered the exam. The office sends an order, the imaging desk reads a line-cited checklist, and either side can see the one-sentence reason for the rule and for any TypeSafe judgment.

## How to Use

The live app is at https://papack-vibecodersna2026.onrender.com. All data in it is synthetic.

> **Note:** This free instance spins down when it is inactive, which can delay requests by 50 seconds or more. Keep this in mind when you first load the page.

1. Download the test fax, [TEST_SCANNED_DOCUMENT.png](TEST_SCANNED_DOCUMENT.png). It is a scanned knee MRI referral from an ordering office.
2. Open the desk at https://papack-vibecodersna2026.onrender.com/desk.
3. On the **Fax** step, click **Upload a PDF, image or text file** and choose the test fax. The app reads the text from the scan and moves to the next step by itself.
4. On the **Gaps** step, the banner says **Auth required**. The payer needs prior authorization for this exam, and the fax has everything the payer's rule asks for, so nothing is listed as missing. Click **Show the citations**.
5. On the **Citations** step, each row is one requirement from the rule. The row shows the fax line that meets it. Click **Build the payer packet**.
6. On the **Packet** step, click **Print the packet**. In the print window, choose **Save as PDF**.

What the app does:

- It reads the fax. A scan is read by Gemini, or by local OCR when Gemini is not available.
- It finds the CPT code on the fax and picks the payer rule for that exam from `rules/`.
- It checks every requirement in the rule against the fax and cites the line that meets it. The verdict comes from the rule file, not from an AI model.
- When something is missing, the **Gaps** step lists it, and the **Ask** step writes a gap request for the ordering office to fill in and fax back. To see this, pick **Case 0847 knee MRI** from **Other orders** on the Fax step. That fax is missing the NPI, laterality and conservative care.

The **Ordering office** page, at https://papack-vibecodersna2026.onrender.com/office, shows the same exchange from the side of the office that sends the order.

## Key metadata

| Item | Value |
| --- | --- |
| Application identifier | `papack-vibecodersna2026` |
| Version | Angular package `0.0.0`. The .NET projects do not set `Version`. |

## Architecture

nginx on port 8080 is the only public port. The browser talks to the Angular app and to `/api`. The API key stays on the API container.

```
Browser
  |
  +-- nginx :8080
        |-- /office  Ordering office: Order, Asked, Reply, Done
        |-- /desk    Imaging desk: Fax, Gaps, Ask, Citations, Packet
        |-- /api     ASP.NET Core
                        |-- rules/*.json
                        |-- samples/*
                        |-- data/prints
                        |-- hackathon.siim.org   (optional prior studies)
                        |-- api.typesafe.ai      (optional clinical judgment)
                        |-- generativelanguage.googleapis.com   (optional scan transcription, Gemini)
                        |-- tesseract + pdftoppm in the API image   (local OCR when Gemini cannot read a scan)
Office PDF printer
  |
  +-- PaPack.Agent watches a folder
        |
        +-- POST /api/intake
```

The verdict comes from the rule files. TypeSafe is called only when a clinical criterion already has a quoted line and is marked `semantic`. A missing line stays missing.

The imaging desk is a linear Material stepper: Fax, Gaps, Ask, Citations, Packet. The ordering office is a second stepper on `/office`: Order, Asked, Reply, Done. The bar at the bottom is the next action. `/loop` is the two-lane problem page. `/gap` and `/packet` are the printable pages.

An order sent from `/office` is the same evaluation the imaging desk opens. The office sees the checklist and can send the paired reply. The rule file and the payer packet stay on the imaging desk.

The rule engine writes one sentence every time it selects a rule, including when no rule is on file. TypeSafe writes one sentence only when a semantic criterion already has a quoted line. A missing line says TypeSafe was not asked, and that line stays missing.

## Project structure

```
.
├── compose.yaml
├── Dockerfile          Single image for one-container hosts
├── render.yaml         Blueprint for that image
├── deploy/nginx.conf
├── certs/              Extra trusted roots for the API and agent images
├── docs/ADS-STE100/    Procedures for both desks
├── rules/              Eleven payer rule files
├── samples/
├── scripts/setup-mac-printer.sh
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
| `rules/knee-mri-005.json` | Knee MRI rule. Requires laterality, NPI, exam findings, X-ray and 6 weeks of conservative care. |
| `rules/ct-sinus-006.json` | CT sinus rule. Requires 12 weeks of symptoms, a nasal steroid and an antibiotic course. |
| `rules/mri-brain-007.json` | Brain MRI for headache. Requires contrast in words, 12 weeks, two failed medications and a neuro exam. |
| `rules/low-back-medicare-008.json` | Second payer for CPT 72148. Its `payerMatch` selects it when the fax names Harborline or Medicare. No red flag is required. |
| `rules/knee-mri-valley.json` | Valley Health knee MRI rule for CPT 73721. Selected only when the fax names Valley Health. |
| `rules/knee-xray-valley.json` | Valley Health knee x-ray rule for CPT 73562. Selected only when the fax names Valley Health. Otherwise no rule is on file. |
| `rules/sinus-ct-northstar.json` | Northstar sinus CT rule for CPT 70486. Selected only when the fax names Northstar. |
| `rules/mri-brain-statecare.json` | StateCare brain MRI rule for CPT 70551. The prior-imaging row is semantic and stays unknown until a line is quoted. |
| `samples/rowe-lumbar-reply.txt` | Dr. Rowe's reply that closes the Rowe gaps. Auth required needs the TypeSafe judge for the neuro row. |
| `samples/knee-0847.txt`, `samples/knee-0847-reply.txt` | Build-plan case 0847: NPI, laterality and conservative care missing, then the office reply. |
| `samples/rowe-lumbar-medicare.txt` | Same story as the Rowe reply for a Medicare Advantage member. Shows payer-specific rules. |
| `samples/ct-sinus.txt`, `samples/mri-brain-refractory.txt` | Auth required for the sinus and brain MRI rules. |
| `samples/lumbar-npi-missing.txt`, `samples/mri-brain-no-contrast.txt` | One blocking gap each: NPI, contrast. |
| `samples/messy-lumbar-ocr.txt` | OCR-damaged labels. A known parser gap: present NPI and Member ID read as missing. |
| `samples/messy-knee-handwritten.txt` | Shorthand fax (Rt, Mbr ID, CPT#, wks) that the knee rule still reads. |
| `samples/*.pdf` | Text-layer PDFs of the Rowe and 0847 faxes and their replies for the print agent. `scanned-no-text.pdf` has no text layer. A text-layer PDF is read on the desk. A scan goes to Gemini and then to local OCR. Status codes are in External services and Background work. |
| `certs/` | PEM roots trusted by the API and agent images. `*.crt` is gitignored. See `certs/README.md`. |
| `docs/ADS-STE100/` | Procedures for the ordering office and the imaging desk, with figures. |
| `src/Api/Evaluation/SampleStatusCache.cs` | Verdict for each sample, computed once for the Other orders list. |
| `src/Api.Tests/expected-verdicts.json` | Expected rule, verdict and unmet criteria for every sample fax, with and without the judge. |
| `EXPECTED-OUTCOMES.md` | Notes for the fail and missing sample faxes. The checked verdicts are in `expected-verdicts.json`. |
| `src/Api/Evaluation/ReferralEngine.cs` | Matches a CPT to a rule and records a line citation for each criterion. |
| `src/Api/Program.cs` | HTTP routes. |
| `src/Web/src/app/desk.html` | Imaging desk. Sample cards, other orders, checklist, gap letter, citations, packet. |
| `src/Web/src/app/office.html` | Ordering-office desk. Send an order, see the ask, send the reply. |
| `src/Web/src/app/loop.html` | Problem page: today's denial loop beside the same-day path. |
| `src/Web/src/styles.scss` | Material theme, local Roboto and Material Icons, cards, and the step bar. |
| `src/Agent/Worker.cs` | Watches the inbox and posts each settled PDF to `/api/intake`. |
| `src/Agent/PdfPrinter.cs` | Starts `ippeveprinter` on macOS when `START_PRINTER` is not `false`. |
| `scripts/setup-mac-printer.sh` | Adds the macOS queue `PA-Pack` that points at that printer. |

## Rules

Eleven rule files are in `rules/`. Several can share a CPT. A rule with `payerMatch` wins when the fax matches that pattern. Otherwise the engine uses the rule for that CPT with no `payerMatch`. CPT 73562 with no Valley Health line has no rule on file.

| Id | Payer | Exam | CPT | Outcome | Selected when |
| --- | --- | --- | --- | --- | --- |
| `LOW-BACK-004` | Demo Commercial | MRI lumbar spine | 72148 | Auth required | Default for 72148. The neuro row is semantic. |
| `LOW-BACK-MEDICARE-008` | Demo Medicare Advantage | MRI lumbar spine | 72148 | Auth required | The fax names Harborline or Medicare. No red-flag row. |
| `SCREEN-MAMMO-002` | Demo Commercial | Screening mammography | 77067 | Auth not required | Age is at least 40 and the exam is screening. |
| `CT-HEAD-003` | Demo Commercial | CT head | 70450 | Auth required | An acute indication is cited. |
| `KNEE-MRI-005` | Demo Commercial | MRI knee | 73721, 73722, 73723 | Auth required | Default knee MRI rule. |
| `KNEE-MRI-VALLEY-011` | Valley Health Plan | MRI knee | 73721 | Auth required | The fax names Valley Health. |
| `KNEE-XRAY-VALLEY-012` | Valley Health Plan | X-ray knee | 73562 | Auth not required | The fax names Valley Health. |
| `CT-SINUS-006` | Demo Commercial | CT sinus | 70486, 70487, 70488 | Auth required | Default sinus rule. |
| `SINUS-CT-NORTHSTAR-005` | Northstar Commercial | CT paranasal sinuses | 70486 | Auth required | The fax names Northstar. |
| `MRI-BRAIN-007` | Demo Commercial | MRI brain | 70551, 70552, 70553 | Auth required | Default brain MRI rule. |
| `MRI-BRAIN-STATECARE-007` | StateCare Medicaid | MRI brain without contrast | 70551 | Auth required | The fax names StateCare. The prior-imaging row is semantic. |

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
| `GEMINI_API_KEY` | API | Key for the Gemini API, sent as the `x-goog-api-key` header. `Gemini:ApiKey` in `src/Api/appsettings.json` is the same setting and is an empty placeholder. Do not commit a real key there. Scans get the "no text layer" answer when the key or the model is empty. |
| `GEMINI_MODEL` | API | Gemini model id. Also `Gemini:Model`. Set this to `gemini-3.5-flash-lite`. Empty by default, so scan reading is off until it is set. |
| `GEMINI_TIMEOUT_SECONDS` | API | Seconds to wait for one Gemini call. Also `Gemini:TimeoutSeconds`. Default 30. A failed call is tried once more. |
| `TESSERACT_TIMEOUT_SECONDS` | API | Seconds local OCR may take for one file. Also `Tesseract:TimeoutSeconds`. Default 60. |
| `TESSERACT_MAX_PAGES` | API | Pages of a scanned PDF that local OCR reads. Also `Tesseract:MaxPages`. Default 10. A longer PDF adds a note that only the first pages were read. |
| `TESSERACT_DPI`, `TESSERACT_LANGUAGE` | API | Render resolution for PDF pages (default 300) and Tesseract language (default `eng`). Also `Tesseract:Dpi` and `Tesseract:Language`. |
| `TESSERACT_PATH`, `PDFTOPPM_PATH`, `PDFINFO_PATH` | API | Paths to the OCR tools. The API image installs them, so these are only for running the API outside Docker. Without them, local OCR is off. |
| `TYPESAFE_API_KEY` | API | Bearer token for `POST https://api.typesafe.ai/v1/systemone`. Semantic rows stay `not configured` when this is empty. The Rowe checklist does not need it. |
| `INTAKE_TOKEN` | API and agent | Shared secret in the `X-Intake-Token` header. Compose defaults it to `demo-intake` when unset. An empty token makes `/api/intake` return 401. |
| `Paths__Rules`, `Paths__Samples`, `Paths__Data` | API | Directories for rule JSON, sample faxes, and saved prints. Compose sets these to `/rules`, `/samples`, and `/data`. |
| `WATCH_PATH` | Agent | Folder the PDF printer writes to. Unset, this is `data/inbox` under the current directory. Compose sets `/data/inbox` and mounts `./data` at `/data`. |
| `INTAKE_URL` | Agent | Where each finished PDF is posted. Unset, this is `http://localhost:8080/api/intake`. Compose sets `http://api:8080/api/intake`. A public desk is used only when this is that desk's `/api/intake` URL. |
| `OFFICE_NAME` | Agent | Name sent as the `office` form field. Unset, this is `Rowe Orthopedics`. |
| `START_PRINTER` | Agent | `false` skips the macOS PDF printer and only watches the folder. Compose sets `false`. |
| `PRINTER_PORT` | Agent | Port for `ippeveprinter`. Unset, this is `8631`. |

Event keys start with `siimrsna_` and stop working on Dec 2, 2026 at 6:00 PM US Central. Do not commit a key. `AGENTS.md` is the full SIIM call contract.

## External services

| Service | URL | When | Client |
| --- | --- | --- | --- |
| SIIM FHIR | `https://hackathon.siim.org/fhir/Patient/{id}` and `ImagingStudy?patient=Patient/{id}&_count=5` | Desk button "Prior studies" | `SiimClient`, header `apikey`, at most 4 calls in flight |
| TypeSafe System One | `POST https://api.typesafe.ai/v1/systemone` | A semantic criterion has a quoted fax line | `TypeSafeJudge`, `Authorization: Bearer` |
| Gemini API | `POST https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent` | An uploaded or printed file has no text layer the desk can read: a scanned PDF, PNG, JPEG or WebP | `GeminiTranscriber`, header `x-goog-api-key`, file sent inline |

TypeSafe only judges a quoted semantic line. The request uses model `jev-latest` and one `noul` question per line: whether the quote documents that criterion. The probability is `answers.{criterion id}.noul`. At least 0.7 is documented, 0.3 or below is not documented, and a value between them needs a person to review. A missing answer or a failed call stays not configured. The desk prints that result as the TypeSafe sentence under the verdict. On the Rowe reply, that sentence says the neuro line is documented, the checklist is empty, and the verdict is Auth required. The original Rowe fax never quotes that line, so TypeSafe is not asked.

No other host is called. The hackathon server has no referral or coverage resources, so faxes are not loaded from it.

When Gemini is not configured, rejects the request, is unavailable or finds no text, local OCR reads the scan: `pdftoppm` renders PDF pages at 300 DPI and `tesseract` reads each page inside the API container. Nothing leaves the container on this path. The transcript decisions then say that Tesseract read the scan and why Gemini did not, and the desk shows the same reason when the upload finishes. If neither reader can read the file, the old answers stand: 422 for no text, 503 when Gemini is unavailable and OCR found nothing.

Gemini only transcribes. It is told to copy the page line by line and to write `[unreadable]` instead of guessing. The rule files still decide every verdict and cite every line. A transcribed fax adds `transcript` decisions: one that says Gemini read a scan, and one for each NPI that fails its check digit, CPT that is not five digits, ICD-10 value with the wrong shape, or unreadable part. Nothing in the transcript is corrected.

A rejected key or model is not retried. The 503 body includes Google's error message, and the API log records that message. The log does not record the key.

There is no Business Associate Agreement for this call. Send only synthetic or demo documents to it.

The key comes from `IGeminiCredentials`. `ConfigurationGeminiCredentials` reads the settings above. To use Google Cloud Secret Manager, register a different `IGeminiCredentials` in `src/Api/Program.cs`.

## HTTP API

| Method | Path | Purpose |
| --- | --- | --- |
| `GET` | `/api/health` | Liveness. |
| `GET` | `/api/samples` | Every catalog entry, including `demo`, the optional `reply` id, and `status`. `status` is the rule-engine verdict for that fax. The first request computes every verdict and later requests reuse them. If TypeSafe cannot be reached, the list still returns and a semantic row stays not configured. |
| `GET` | `/api/samples/{id}` | Fax text for one sample, plus its reply id when one is paired. |
| `GET` | `/api/rules/{id}` | Raw rule JSON, for example `LOW-BACK-004`. |
| `POST` | `/api/evaluations` | Body `{ text, source, officeName, patientId }`. Returns the verdict, checklist, cited rows, and `decisions`. `source` `office` also stores a delivery the imaging desk opens. |
| `POST` | `/api/extract` | Multipart PDF, PNG, JPEG or WebP from the desk. Returns `{ text, origin, note }`, where `origin` is `text-layer`, `gemini` or `tesseract`, and `note` says why local OCR was used. Returns 422 when no text can be read, 413 over 14 MB, 415 for other types including TIFF, and 503 when Gemini is unavailable. |
| `POST` | `/api/intake` | Multipart PDF from the print agent. Requires `X-Intake-Token`. Reads text the same way as `/api/extract`, with the same status codes. |
| `GET` | `/api/deliveries` | Recent print deliveries. |
| `POST` | `/api/prints/gap` or `/api/prints/packet` | Stores an HTML copy of the current trace under the data directory. |
| `GET` | `/api/prior-studies?patient={id}` | One patient's imaging studies from the hackathon server. |

The Angular routes are `/loop`, `/office`, `/desk`, `/gap`, and `/packet`.

On `/office`, choose the Rowe fax, the Medicare lumbar fax, or case 0847. The Asked step shows only the checklist and the decision sentences. A paired `reply` in `samples/catalog.json` is what Reply sends. Medicare has no reply because that order is already complete. Done says the imaging center has a packet, or names the lines it is still waiting on.

On `/desk`, the two script cards stay Dr. Rowe and screening mammography. Other orders is a list of the rest of the catalog, and each order shows the verdict from `GET /api/samples`. Choosing one loads `GET /api/samples/{id}` and posts the fax text to `POST /api/evaluations`. The decision sentences sit under the verdict. With `TYPESAFE_API_KEY` set, the Rowe reply in that list is Auth required. The bottom bar is still the next action. Open the imaging desk before sending from the office if you want that delivery to appear on its own. The desk ignores deliveries that were already stored when it opened.

Regenerate the sample PDFs from the text faxes. The list is `SamplePdfs` in `src/Api/Program.cs`.

```bash
dotnet run --project src/Api -- write-sample
```

## Background work

`PaPack.Agent` is a .NET worker. It polls `WATCH_PATH` every two seconds for `*.pdf`. A file is uploaded only after its size has stayed the same for one second and the file can be opened exclusively, so a spool that is still writing is left alone. The upload is one `POST` to `INTAKE_URL`. The multipart field `file` is the PDF, the field `office` is `OFFICE_NAME`, and the header `X-Intake-Token` is `INTAKE_TOKEN`. The client uses the scheme in `INTAKE_URL`. The local desk is plain HTTP. A public desk receives jobs only after `INTAKE_URL` is that desk's `/api/intake` URL, and the URL starts with `https://` when the desk does. One upload waits up to 3 minutes. The agent does not read rules and does not call TypeSafe or Gemini. The desk does that after intake.

| Intake status | What the agent does |
| --- | --- |
| `200` | Moves the PDF to the `sent` folder beside the inbox. |
| `422`, `413`, `415` | Moves it to `rejected`. `422` means no text could be read, `413` means the file is over 14 MB, and `415` means the type is unsupported. |
| `401`, `503`, and any other status | Leaves the file in the inbox. The next try waits 5 seconds, then 10, 20, 40, and so on, up to 5 minutes. |
| Network error or timeout | Same backoff. The file stays in the inbox. |

Unset, `WATCH_PATH` is `data/inbox` under the current directory, `INTAKE_URL` is `http://localhost:8080/api/intake`, `OFFICE_NAME` is `Rowe Orthopedics`, and `PRINTER_PORT` is `8631`. Compose sets the watch path to `/data/inbox`, the intake URL to `http://api:8080/api/intake`, and `START_PRINTER` to `false`.

### PDF printer

On macOS, when `START_PRINTER` is not `false` and `/usr/bin/ippeveprinter` exists, the same process starts a PDF printer. It listens on `127.0.0.1:8631` and writes each finished job into `WATCH_PATH`. The process arguments are `-f application/pdf -F application/pdf -d <inbox> -k -p 8631 -r off`, and the printer name is `PA Pack`. `-d` is the spool directory. The agent does not start the printer on other operating systems, or when `START_PRINTER=false`.

`scripts/setup-mac-printer.sh` checks that something is listening on port 8631, then runs `lpadmin` once. That adds a queue named `PA-Pack` with the device URI `ipp://127.0.0.1:8631/ipp/print`. The script asks for an administrator password. Later prints use that queue:

```bash
lp -d PA-Pack samples/rowe-lumbar.pdf
```

Finished jobs land in `data/sent`. A Windows office can drop PDFs in the same inbox later. This repository does not install a Windows printer.

Do not run the Compose agent and `dotnet run --project src/Agent` at the same time. Both would upload the same file. The host commands are in Deployment.

## Deployment

```bash
docker compose up --build
```

Open `http://localhost:8080`. The API listens on port 8080 inside the Docker network. nginx publishes host port 8080.

The API and agent images trust extra PEM roots in `certs/`, one `.crt` file per root. Use them when an HTTPS inspection proxy makes `dotnet restore` fail with `UntrustedRoot`, or when the API cannot reach Gemini, TypeSafe, or the hackathon server. With no `.crt` files, the images are unchanged. The export command is in `certs/README.md`. Rebuild with `docker compose up --build` after you add a root.

Saved print HTML is in the `papack-data` volume at `/data/prints`. Drop `samples/rowe-lumbar.pdf` into `data/inbox` to exercise the agent.

To print from this Mac into that inbox, stop the Compose agent first so only one watcher is running. From the repository root:

```bash
docker compose stop agent
dotnet run --project src/Agent
```

In another terminal, after the log says the printer is listening:

```bash
scripts/setup-mac-printer.sh
lp -d PA-Pack samples/rowe-lumbar.pdf
```

The setup command adds a queue named `PA-Pack` and asks for an administrator password once. Later prints use that queue. Finished jobs land in `data/sent`. With `INTAKE_URL` unset, those jobs post to `http://localhost:8080/api/intake`. To send them to a public desk, set `INTAKE_URL` to that origin plus `/api/intake` and set `INTAKE_TOKEN` to the token configured on that desk before `dotnet run --project src/Agent`. Use `https://` when the desk is served that way. The token has to match. A Windows office can use the same inbox contract later. This repository does not install that printer.

### Render

Render runs one container per service and does not read `compose.yaml`. The root `Dockerfile` builds a single image for it: the Angular desk, the API with Tesseract, and the `rules` and `samples` folders. The API serves the desk itself, so nginx and the web container are not used. The API listens on Render's `PORT`.

1. Push the repository to GitHub.
2. In Render, choose New, then Blueprint, and pick the repository. Render reads `render.yaml` and creates the `papack` web service.
3. Fill in the secrets Render asks for: `GEMINI_API_KEY`, `TYPESAFE_API_KEY` and `SIIM_API_KEY`. Leave any of them empty to keep that feature off. `GEMINI_MODEL` is set in `render.yaml`. `INTAKE_TOKEN` is generated.
4. Open the service URL. `/api/health` is the health check.

To point a local print agent at the hosted desk, copy `INTAKE_TOKEN` from the Render dashboard and run:

```bash
INTAKE_URL=https://<your-service>.onrender.com/api/intake INTAKE_TOKEN=<token> dotnet run --project src/Agent
```

Things that differ from Compose:

- Saved prints and recent deliveries are lost on every deploy or restart. The container disk is not kept. A Render persistent disk mounted at `/data` keeps the prints.
- The free plan sleeps when idle, so the first request after a pause is slow.
- The desk has no login. Anyone with the URL can use it and spend the Gemini and TypeSafe quota.
- Send only synthetic or demo documents. There is no Business Associate Agreement for Gemini.

Build and run the Render image locally:

```bash
docker build -t papack .
docker run --rm -p 10000:10000 -e PORT=10000 papack
```

## Development notes

Rule files decide the verdict. A rule has an id, CPT codes, an `outcome` of `auth-required` or `auth-not-required`, and criteria. Each criterion has a sentence, a regex `extract`, and a `missing` status of `blocking` or `unknown`. Payer logic does not live in C# conditionals.

Several rules can share a CPT. A rule may set `payerMatch`, a regex run against the fax. The engine picks the first rule for the CPT whose `payerMatch` matches, and otherwise the rule for that CPT with no `payerMatch`. Every criterion must be met for Auth required, so a rule cannot express "red flag or conservative care". Express payer differences as separate rules or `min` thresholds.

`TextExtractor` reads an upload in order: the text layer the desk writes, then `FallbackTranscriber`, which tries Gemini and then Tesseract. A PDF the desk wrote never reaches either reader. `POST /api/evaluations` takes optional `textOrigin` and `textNote`. The desk sends them for a transcribed scan so the transcript decisions come first. nginx waits up to 180 seconds for `/api`, which covers two Gemini tries and local OCR. Tests in `src/Api.Tests/TextExtractionTests.cs` use a fake transcriber and a fake HTTP handler. They make no Gemini calls.

`ReferralEngine.StatusFor` ignores a model result when the fax has no matching span. Each evaluation adds a `rule` decision. A semantic row with no quote adds "TypeSafe was not asked." A quoted semantic row adds one TypeSafe sentence: documented, not documented, needs a person to review, or not configured. Not configured cannot complete the packet. `TypeSafeJudge` reads `answers` and still accepts an older `nouls` body. `src/Api.Tests/TypeSafeJudgeTests.cs` checks the 0.7 and 0.3 thresholds against that `answers` shape.

Tests in `src/Api.Tests/ReferralEngineTests.cs` cover the Rowe checklist, the not-asked sentence, the judged Rowe reply, the Medicare rule sentence, a knee x-ray with no Valley Health line, screening mammography, CT head, an unknown CPT, and the PDF round trip. `src/Api.Tests/SampleCatalogTests.cs` runs every sample fax against `expected-verdicts.json`, checks that every fax is in the catalog, checks reply ids, checks the committed PDFs against their text, and checks payer selection. Add an entry to `expected-verdicts.json` when you add a sample.

```bash
dotnet test PaPack.slnx
```

The UI uses Angular Material only, plus the CDK package Material requires. Screens are standalone components with signals. Fonts are the Roboto and Material Icons files in `src/Web/public/fonts`. The theme is declared in `src/Web/src/styles.scss`. There is no prebuilt theme stylesheet.

The SIIM limits in `AGENTS.md` and `.cursor/rules/siim-hackathon-api.mdc` still apply to any new hackathon call: page results, do not crawl, and do not upload real patient data. Prints are stored locally and are not posted back to the hackathon server.
