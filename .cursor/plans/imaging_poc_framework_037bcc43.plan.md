---
name: Imaging PoC framework
overview: Stand up a Docker-based imaging informatics workbench that reads the SIIM Hackathon FHIR and DICOMweb servers, caches safely, and lets you add workflow screens and AI steps. Applications are ASP.NET Core and Angular. The API key stays on the server.
todos:
  - id: compose-shell
    content: Add compose.yaml, nginx, OHIF app-config, and env example so one origin serves the Angular app, the .NET API, and the DICOMweb proxy
    status: pending
  - id: siim-gateway
    content: Implement the ASP.NET Core SIIM client, a 4-request semaphore, SQLite metadata cache, and disk instance cache
    status: pending
  - id: reading-workflow
    content: "Register the reading workflow: worklist, jacket, OHIF launch, local FHIR-shaped result bundle"
    status: pending
  - id: ai-providers
    content: Call TypeSafe over HTTP from .NET, and add an optional OpenAI-compatible model provider with a source check
    status: pending
  - id: workbench-ui
    content: Build the Angular Material worklist, jacket, viewer frame, and analysis panel with no other UI packages
    status: pending
  - id: verify
    content: Test retry, cache, and result shape; run the stack and check the workbench in the browser
    status: pending
isProject: false
---

# Imaging informatics PoC framework

A local workbench for trying radiology workflows against the SIIM Hackathon server. Applications are ASP.NET Core and Angular. OHIF is the embedded DICOMweb viewer, not an application we write. The first workflow is a reading workbench: worklist, patient jacket, viewer, and an analysis panel. Later proofs of concept register the same way.

This is a web workbench, so it does not use the Electron or SQL Server desktop shell, and it does not use Revascent Azure AD. The hackathon identity is `SIIM_API_KEY` on the server. Angular uses standalone components and signals. The only UI library is Angular Material.

TypeSafe has no .NET SDK. The API calls `POST https://api.typesafe.ai/v1/systemone` with `Authorization: Bearer` from `TYPESAFE_API_KEY`. Image and Box questions send `TypeSafe-Danger-Zone-Images: true`. Jev returns typed judgments. .NET code decides what to store and show.

## Architecture

```mermaid
flowchart LR
  browser[Browser]
  nginx[nginx]
  angular[Angular app]
  ohif[OHIF viewer]
  api[ASP.NET Core API]
  cache[Disk and SQLite cache]
  siim[hackathon.siim.org]
  jev[TypeSafe Jev]
  model[Optional model API]

  browser --> nginx
  nginx --> angular
  nginx --> ohif
  nginx --> api
  ohif -->|"DICOMweb via proxy"| api
  api --> cache
  api --> siim
  api --> jev
  api --> model
```

- The browser never sees `SIIM_API_KEY` or `TYPESAFE_API_KEY`. nginx on port 8080 serves the Angular app, OHIF, `/api`, and `/dicomweb`. `/dicomweb` uses `proxy_buffering off` and a long `proxy_read_timeout` so instance bytes stream through.
- OHIF (`ohif/app`, tag pinned when the image is pulled) points only at the local `/dicomweb` proxy. The proxy adds `apikey`, speaks QIDO-RS and WADO-RS, and serves cached instances.
- The API is one ASP.NET Core process on the current .NET LTS. A `SemaphoreSlim` caps SIIM calls at 4 in flight, matching [AGENTS.md](AGENTS.md). Extra replicas would multiply that cap on a shared server. `HttpClient` retries `429` after `Retry-After`, and `502`/`503`/`504` a few times. It does not retry `403`, `404`, or `413`.
- Repeat views and repeat analysis read the local cache. A study is retrieved only when opened, with FHIR `_count` and QIDO `limit`. Nothing crawls the server.
- Metadata and workflow results sit in SQLite through EF Core. That store is a local cache, not a SQL Server application database. DICOM bytes sit on a disk volume keyed by SOP Instance UID.

## Reference workflow

Reading workbench, registered as `reading`:

- Worklist from `Patient?name=SIIM` and each patient’s `ImagingStudy`, stored in SQLite.
- Jacket from the Patient resource plus related Condition, DiagnosticReport, and Observation resources already on the server.
- Open sends OHIF to that Study Instance UID inside an Angular frame.
- Analyze builds state from the jacket and series descriptions, plus one rendered PNG (`/frames/1/rendered`). One TypeSafe request asks a Noul (is there a reportable finding described), a Choice (modality-appropriate next step), and a Score (urgency). If a rendered image is available, a Box asks where the described finding is. Code applies thresholds and writes the result. No second model call unless `MODEL_API_URL` is set.
- If a generative model is configured, its text is checked with a TypeSafe Noul against the FHIR source text. Low agreement is stored as needs review, not shown as a finding.
- Results are saved locally as a FHIR R5 bundle shaped like IHE AI Results: Observation and DiagnosticReport pointing at the ImagingStudy. They are not posted back to the hackathon server unless you call submit. Local files survive the 3:00 AM Eastern reset; server uploads do not.

## Extension points

- `src/Api/Workflows/` — a workflow class exposes `Id`, the FHIR queries it needs, and `AnalyzeAsync(context)`. The reading workflow is the template. Register it in DI.
- `src/Api/Ai/` — `IJudgmentProvider` (TypeSafe HTTP) and `IModelProvider` (OpenAI-compatible HTTP, so vLLM, Ollama, or a hosted API). Missing keys return a typed not-configured result, and the UI says so.
- `src/Web` — Angular routes for the worklist, jacket, and a right-hand panel. `GET /api/workflows` tells the UI what is registered. A new workflow adds a lazy route and a panel, and reuses the viewer slot. Every screen uses Angular Material components only.
- Viewer slot is OHIF by default. Another screen can launch the same `/viewer` URL with a Study Instance UID.

## Layout

- [compose.yaml](compose.yaml) — `nginx`, `api`, `web`, `ohif`. Named volume for cache and results.
- [src/Api](src/Api) — ASP.NET Core, EF Core SQLite, the SIIM `HttpClient` pipeline, TypeSafe HTTP client, disk cache.
- [src/Web](src/Web) — Angular standalone app and signals. UI dependencies are `@angular/material` and the `@angular/cdk` package Material requires. No other UI packages, CSS frameworks, icon sets, or component libraries. OHIF stays in its own container and is not an Angular dependency.
- [src/Api.Tests](src/Api.Tests) — xUnit with a stubbed `HttpMessageHandler`.
- [deploy/nginx.conf](deploy/nginx.conf) and [deploy/ohif/app-config.js](deploy/ohif/app-config.js).
- [.env.example](.env.example) — `SIIM_API_KEY`, `TYPESAFE_API_KEY`, optional `MODEL_API_URL`, `MODEL_API_KEY`, `MODEL_NAME`.
- Cache and result files stay gitignored. A committed JSON schema documents the result bundle.

## Web UI

The Angular app loads Angular Material and nothing else for design. Screens use Material components, the Material theme, Material typography, and Material icons. Spacing, density, and color come from that theme.

The reading workbench uses a toolbar, a navigation layout, a table for the worklist, lists or cards for the jacket, form fields and buttons for actions, a progress indicator while data loads, and a snack bar for errors. The analysis panel is a Material side panel or tab group. Empty and error states use the same components.

A new workflow screen follows the same rule. Add a Material component before adding a package.

## SIIM rules baked in

- Header `apikey`, key only from the environment, FHIR `application/fhir+json`, QIDO `application/dicom+json`, WADO `multipart/related; type=application/dicom`.
- Retry `429` using `Retry-After`, and `502`/`503`/`504` a few times. Stop on `403`, `404`, and `413`.
- FHIR bodies under 10 MB and STOW bodies under 100 MB if a later workflow uploads. This framework does not upload on analyze.
- No real patient data. No scanners or load tests.

## Verification

- xUnit tests with a stubbed handler for the semaphore, retry behavior, cache hit path, and result bundle shape.
- `docker compose up` serves the workbench at `http://localhost:8080`.
- Without a SIIM key, the worklist shows a clear configuration error. With a key, it loads a single page of SIIM demo patients and opens one study in OHIF.
- With a TypeSafe key, Analyze on that study returns judgments and stores the local bundle. Without it, the panel explains that the provider is not configured.
- Browser check of the worklist, jacket, viewer launch, and analysis panel, including the empty and error states.
