# papack-vibecodersna2026

Instructions for code that calls the SIIM Hackathon server. This repository does not contain an application.

## Key metadata

| Item | Value |
| --- | --- |
| Repository | [afuhriman-revascent/papack-vibecodersna2026](https://github.com/afuhriman-revascent/papack-vibecodersna2026) |
| Application identifier | `papack-vibecodersna2026` |
| Version | Not declared. No `package.json`, `.csproj`, or other version manifest is in the tree. |

## Architecture

The tree is documentation and one Cursor rule. Nothing in the repository opens a socket.

```
Cursor agent
    |
    +-- .cursor/rules/siim-hackathon-api.mdc   (always applied)
    |
    +-- AGENTS.md                               (full server contract)
            |
            +-- documents calls to https://hackathon.siim.org
```

`SIIM-AGENTS.md` points at `AGENTS.md`. `.cursor/plans/imaging_poc_framework_037bcc43.plan.md` is a design note for an ASP.NET Core and Angular workbench. Its tasks are still pending. No project file, Docker Compose file, or source directory implements that design.

## Project structure

```
.
├── AGENTS.md
├── SIIM-AGENTS.md
├── references.md
├── .env.example
├── .gitignore
└── .cursor/
    ├── plans/imaging_poc_framework_037bcc43.plan.md
    └── rules/siim-hackathon-api.mdc
```

| Path | Role |
| --- | --- |
| `AGENTS.md` | Server contract copied from the SIIM hackathon docs. Includes the Python `requests` example. The file header says it is generated from `agents/siim-api.md`; edit that upstream source, not this copy, when the contract changes. |
| `SIIM-AGENTS.md` | Tells agents to read `AGENTS.md` and the Cursor rule. |
| `references.md` | Link to the SIIM AI-agent getting-started page. |
| `.env.example` | Names the environment variable for the API key. The value is empty. |
| `.gitignore` | Ignores `.env`. |
| `.cursor/rules/siim-hackathon-api.mdc` | Always-applied summary of the same contract. |
| `.cursor/plans/imaging_poc_framework_037bcc43.plan.md` | Unbuilt workbench plan. |

## Prerequisites

No runtime, compiler, or database is required to read this repository.

A client written from `AGENTS.md` needs Python 3 with the `requests` package, and a SIIM event API key. The documented sample is the only code in the repo, and it is an example inside `AGENTS.md`, not a module you can run.

## Configuration

Copy the example and set the key locally. `.env` is gitignored.

```bash
cp .env.example .env
```

| Variable | File | Controls |
| --- | --- | --- |
| `SIIM_API_KEY` | `.env` (not committed) | Value sent as the lowercase HTTP header `apikey`. Event keys start with `siimrsna_` and stop working on Dec 2, 2026 at 6:00 PM US Central. |

Do not hard-code, log, print, or commit the key. `AGENTS.md` says to treat a committed key as public.

## External service contract

No file in this repository performs an HTTP call. `AGENTS.md` is the contract for any code that does. Base URLs must keep the trailing path. Nothing else on the host is part of the participant API.

| Service | Base URL | When a client would call it |
| --- | --- | --- |
| FHIR R5 (HAPI FHIR) | `https://hackathon.siim.org/fhir/` | Default clinical and imaging metadata API. |
| FHIR R4 (HAPI FHIR) | `https://hackathon.siim.org/fhir-r4/` | Only when a library speaks R4. |
| DICOMweb (Orthanc) | `https://hackathon.siim.org/dicomweb/` | QIDO-RS, WADO-RS, and STOW-RS. |
| WADO-URI | `https://hackathon.siim.org/wadouri/` | Only when a tool cannot use DICOMweb. |

Header on every request: `apikey: <SIIM_API_KEY>`. There is no OAuth, bearer token, or query-string key.

| Exchange | Header |
| --- | --- |
| FHIR | `Accept: application/fhir+json` |
| QIDO-RS | `Accept: application/dicom+json` |
| WADO-RS instance retrieve | `Accept: multipart/related; type=application/dicom` |
| Rendered frame | Append `/frames/1/rendered`. `Accept: image/png` or `Accept: image/jpeg`. |
| STOW-RS | `POST /dicomweb/studies` with `Content-Type: multipart/related; type=application/dicom`. |

Documented starting queries:

```
GET /fhir/Patient?name=SIIM
GET /fhir/ImagingStudy?patient=siimandy
GET /dicomweb/studies?00100010=SIIM*
GET /dicomweb/studies/{StudyInstanceUID}/series
GET /dicomweb/studies/{StudyInstanceUID}/series/{SeriesInstanceUID}/instances
```

Limits from `AGENTS.md`: 15 requests per second per key, short bursts up to 40; a shared server cap; FHIR bodies at most 10 MB; STOW bodies at most 100 MB per request. At most 4 requests in flight. Page with FHIR `_count` or QIDO-RS `limit` and `offset`. Retry `429` after `Retry-After`, and `502`, `503`, and `504` a few times. Do not retry `403`, `404`, or `413`.

The server holds synthetic or de-identified demo data. Do not upload real patient data. Uploads are deleted at 3:00 AM US Eastern. The server can be down for up to 10 minutes at that time. Do not run scanners, fuzzers, or load tests against it.

Human-readable docs: https://imaginginformatics.github.io/hackathon-docs/

The Python example in `AGENTS.md` uses `requests`, reads `SIIM_API_KEY` from the environment, and retries only `429` and `5xx`.

## Development notes

Read `AGENTS.md` before adding any client. The Cursor rule restates the same limits so an agent session applies them without opening that file first.

The workbench described in `.cursor/plans/imaging_poc_framework_037bcc43.plan.md` is not in the tree. Adding it means new source, not a change to these instruction files. When the upstream SIIM agent guide changes, replace `AGENTS.md` from https://raw.githubusercontent.com/ImagingInformatics/hackathon-docs/main/agents/AGENTS.md and keep the Cursor rule aligned with it.
