# PA Pack - Extraction Fallback Chain (LIVE -> TIMEOUT -> CACHE -> SIMULATE)

**Status:** v1, Dec 1 2026.
**Why:** The Gemini API auth-key rollout is broken platform-wide (401 `ACCESS_TOKEN_TYPE_UNSUPPORTED` on every documented auth method, reported on the Google developer forum since Oct 2026, unfixed as of Dec 1). The demo must not depend on Google fixing it.

## The chain

```
LIVE  ->  (8s timeout)  ->  CACHE  ->  SIMULATE
 |            |              |            |
 real call   gives up       committed    explicit
 per page    gracefully     fixture      rehearsal
                            JSON         mode
```

The API tries LIVE. If the call fails, hangs, or exceeds 8 seconds, it falls to the CACHE fixture for that fax. If no fixture exists (or `PAACK_EXTRACT_MODE=simulate` is set), it serves the SIMULATE path. The response shape is identical in every mode - downstream code cannot tell which path served it.

## Modes (env var: `PAACK_EXTRACT_MODE`)

| Mode | Value | Behavior |
|---|---|---|
| Auto (default) | `auto` | LIVE attempt, 8s timeout, falls back to CACHE, then SIMULATE |
| Live only | `live` | LIVE only; hard-fail on error (for extraction testing) |
| Cache only | `cache` | Fixtures only; no outbound calls (stage wifi insurance) |
| Simulate | `simulate` | Fixed demo responses, no files needed (rehearsal mode) |

Existing env vars unchanged: `GEMINI_API_KEY`, `GEMINI_MODEL` (+ optional `OPENROUTER_API_KEY` as the alternate live provider - same response shape, different base URL).

## Fixture contract

- Location: `fixtures/extraction/<sample-id>.json` - one per demo fax, committed to the repo.
- Schema: exactly the JSON the LIVE call returns (verbatim transcript + structured fields: payer, NPI, ICD-10, CPT, laterality, contrast, conservative therapy + self-reported illegible/low-confidence flags).
- Rule: **a fixture is only ever written from a successful extraction run** (LIVE model or OCR pipeline). No hand-authoring fixture content - the fixture must be what the pipeline actually returned, or the demo lies.
- Golden case: `fixtures/extraction/messy-lumbar-ocr.json` must show NPI `1740298635` and the Member ID extracted (the fields the regex parser misses) - that is the proof-of-value moment.

## What each workstream does

- **Extraction (Gabriel):** the extraction lane emits this JSON shape and writes fixtures from real runs. Optional: accept `OPENROUTER_API_KEY` as a second live provider - same shape, small change, ~30 lines. The lane is demo-ready even if the LIVE model call never works this week.
- **API (Adam):** the 8s timeout + mode switch in the API; surface the active mode in the UI (one small badge: LIVE / CACHE / SIMULATE). The badge matters for the demo - it shows judges the degradation is designed, not accidental.
- **Demo data (Maria):** keep demo script aligned with which mode is active on stage.

## Demo choreography impact

None. The automation story (inbox drop -> agent intake -> cross-desk delivery -> checklist fills -> verdict) is independent of extraction provider. The fax-extraction screen shows the cached transcript and red-flagged illegible fields exactly as LIVE would render them.

## Known limitation (honest framing for judges)

On stage the extraction is served from fixtures captured from real pipeline runs (or SIMULATE if no fixture exists); the model call itself is a designed fallback away, not a fabrication - fixtures are written only from real responses, and the mode badge discloses which is active.
