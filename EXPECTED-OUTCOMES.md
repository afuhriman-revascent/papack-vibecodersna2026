# Synthetic case pack - expected outcomes

Validated 11/30/2026 against the merged rules in `rules/` (regex-level check: every
criterion below was confirmed to match, min-fail, or not-match as listed).

Same patients as the existing catalog (SIIM synthetic set). All faxes synthetic.

| Sample | Rule | Expected | Why |
| --- | --- | --- | --- |
| lumbar-commercial-clean | LOW-BACK-004 | all criteria PASS -> AUTH REQUIRED, packet ready | clean fax: CPT, provider, NPI, member ID, low back pain, 8 wks PT, progressive weakness (red flag), no focal neurologic deficit |
| lumbar-medicare-short-pt | LOW-BACK-MEDICARE-008 | conservative-care FAIL (3 < 6 wks), rest pass -> denial-risk verdict + gap request | Medicare variant needs 6+ wks; fax documents only 3 |
| knee-conservative-short | KNEE-MRI-005 | conservative-care FAIL (4 < 6), x-ray MISSING -> 2 gaps | no radiograph mentioned; PT only 4 weeks |
| sinus-duration-short | CT-SINUS-006 | duration FAIL (8 < 12 wks), rest pass | steroid + antibiotic present, symptoms too short |
| sinus-no-antibiotic | CT-SINUS-006 | antibiotic MISSING, rest pass | worded to avoid the antibiotic regex (says "antimicrobial") |
| brain-med-fail-count | MRI-BRAIN-007 | medication-trials FAIL (1 < 2), rest pass | only nortriptyline failed |
| ct-head-no-acute | CT-HEAD-003 | acute MISSING, rest pass | gradual-onset headaches, no acute language |
| mammo-age-under-40 | SCREEN-MAMMO-002 | age FAIL (38 < 40), rest pass | screening is auth-not-required but order is incomplete |

Design intent: every rule now has at least one PASS-style and one FAIL/MISSING-style
case, so the demo can show verdicts flipping both ways and the UNKNOWN->gap-request
loop (x-ray missing, antibiotic missing, acute missing) rather than only denials.

Note on phrasing traps avoided:
- "no antimicrobial course" instead of "no antibiotic" (regex would false-match)
- no x-ray/radiograph/XR tokens in knee-conservative-short (would false-pass x-ray)
- "gradual-onset" instead of any acute-trigger phrase in ct-head-no-acute
