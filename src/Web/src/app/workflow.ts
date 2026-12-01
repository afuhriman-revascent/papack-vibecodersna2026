import { CriterionRow, EvaluationTrace } from './pack.service';

// 'hold' is the amber used for verdicts such as Auth required.
// 'unknown' has its own style: the fax does not say either way, so the desk asks instead of guessing.
export function chipClass(status: string): string {
  if (status === 'met') {
    return 'pp-chip pp-chip--ready';
  }
  if (status === 'unknown') {
    return 'pp-chip pp-chip--unknown';
  }
  if (status === 'hold' || status === 'needs review' || status === 'not configured') {
    return 'pp-chip pp-chip--hold';
  }
  return 'pp-chip pp-chip--alert';
}

export function verdictChipClass(verdict: string): string {
  return chipClass(verdict === 'Auth not required' ? 'met' : verdict === 'Auth required' ? 'hold' : 'blocking');
}

export function statusLabel(status: string): string {
  if (status === 'blocking') {
    return 'Missing';
  }
  return status.replace(/\b\w/g, (letter) => letter.toUpperCase());
}

// Demo values for the imaging center. Replace with the center's real numbers.
export const FACILITY = {
  name: 'Riverside Imaging Center',
  phone: '(312) 555-0100',
  fax: '(312) 555-0101',
};

interface GapWording {
  label: string;
  need: string;
  question: string;
}

// How a gap reads on the checklist and in the gap letter. Keyed by the criterion id in rules/*.json.
// A criterion with no entry falls back to its rule sentence.
const GAP_WORDING: Record<string, GapWording> = {
  npi: { label: 'NPI', need: 'need 10 digits', question: 'Ordering provider NPI (10 digits)' },
  'ordering-provider': { label: 'Ordering provider', need: 'need a name', question: 'Ordering provider name' },
  'member-id': { label: 'Member ID', need: "need the ID on the member's card", question: 'Member ID' },
  cpt: { label: 'CPT', need: 'need the CPT for this exam', question: 'CPT code for the requested exam' },
  diagnosis: { label: 'Diagnosis', need: 'need an ICD-10 code or indication', question: 'Diagnosis (ICD-10) or indication' },
  'conservative-care': {
    label: 'Conservative care',
    need: 'need {weeks} of documented care',
    question: 'Conservative care tried and for how long, {weeks} (attach notes)',
  },
  'red-flag': {
    label: 'Red flag',
    need: 'need a documented red-flag symptom',
    question: 'Red-flag symptoms, if any (for example progressive weakness, bowel or bladder change)',
  },
  'neuro-deficit': {
    label: 'Progressive neurologic deficit',
    need: 'the fax does not say',
    question: 'Is there a progressive neurologic deficit? (yes / no, attach exam)',
  },
  'prior-imaging': {
    label: 'Prior head imaging',
    need: 'the fax does not say',
    question: 'Prior head CT or MRI (date and result, or none)',
  },
  laterality: { label: 'Laterality', need: 'need left, right or bilateral', question: 'Laterality (L / R / bilateral)' },
  'exam-findings': {
    label: 'Exam findings',
    need: 'need findings of internal derangement',
    question: 'Knee exam findings (McMurray, locking, catching, effusion)',
  },
  'mechanical-symptoms': {
    label: 'Mechanical symptoms',
    need: 'need locking, catching or giving way',
    question: 'Mechanical symptoms (locking, catching, giving way)',
  },
  'x-ray': { label: 'Knee X-ray', need: 'need radiographs on file', question: 'Knee X-ray date and result (attach report)' },
  contrast: { label: 'Contrast', need: 'need with, without, or both', question: 'Contrast (with / without / without then with)' },
  duration: { label: 'Symptom duration', need: 'need {weeks}', question: 'How long symptoms have lasted, {weeks}' },
  'medication-trials': {
    label: 'Failed medications',
    need: 'need 2 or more',
    question: 'Medications tried and failed (need 2 or more, list them)',
  },
  'neuro-exam': { label: 'Neurologic exam', need: 'need exam documentation', question: 'Neurologic exam findings (attach note)' },
  'nasal-steroid': {
    label: 'Nasal steroid',
    need: 'need a documented course',
    question: 'Intranasal steroid tried (name and how long)',
  },
  antibiotic: { label: 'Antibiotic course', need: 'need at least one course', question: 'Antibiotic courses tried (name and dates)' },
  'antibiotic-trial': { label: 'Antibiotic trial', need: 'need a documented trial', question: 'Antibiotic trial (name and dates)' },
  chronicity: {
    label: 'Chronicity',
    need: 'need symptoms beyond 10 days',
    question: 'How long symptoms have lasted, or whether they recur',
  },
  acute: { label: 'Acute indication', need: 'need the acute finding', question: 'Acute indication (onset and findings)' },
  age: { label: 'Patient age', need: 'need age 40 or older', question: 'Patient age' },
  screening: { label: 'Screening indication', need: 'need the reason for the exam', question: 'Reason for the exam (screening or symptoms)' },
};

const STATUS_WORD: Record<string, string> = {
  blocking: 'MISSING',
  'not met': 'NOT MET',
  unknown: 'UNKNOWN',
  'needs review': 'NEEDS REVIEW',
  'not configured': 'NOT CHECKED',
  'not found': 'MISSING',
  met: 'MET',
};

function weeksIn(sentence: string): string {
  const match = /(\d+)\s*weeks?/i.exec(sentence);
  return match ? `${match[1]}+ weeks` : 'how many weeks';
}

function wording(row: CriterionRow): GapWording {
  const known = GAP_WORDING[row.criterionId];
  if (!known) {
    const sentence = row.sentence.trim().replace(/\.$/, '');
    return { label: sentence, need: '', question: sentence };
  }
  const weeks = weeksIn(row.sentence);
  return {
    label: known.label,
    need: known.need.replace('{weeks}', weeks),
    question: known.question.replace('{weeks}', weeks),
  };
}

/** "NPI - MISSING (need 10 digits)": the gap, not the rule. */
export function gapText(row: CriterionRow): string {
  const words = wording(row);
  const status = STATUS_WORD[row.status] ?? row.status.toUpperCase();
  return `${words.label} - ${status}${words.need ? ` (${words.need})` : ''}`;
}

/** A fillable question for the gap letter. */
export function gapQuestion(row: CriterionRow): string {
  return wording(row).question;
}

export function isUnknown(row: CriterionRow): boolean {
  return row.status === 'unknown';
}

export interface LetterFacts {
  patient: string;
  dob: string;
  memberId: string;
  cpt: string;
  exam: string;
}

const NOT_ON_FAX = 'Not on the fax';

function first(text: string, pattern: RegExp): string | null {
  const match = pattern.exec(text);
  const value = match?.[1]?.trim();
  return value ? value : null;
}

/** Patient and order facts for the gap letter header, read from the fax text. */
export function letterFacts(trace: EvaluationTrace): LetterFacts {
  const text = trace.text;
  return {
    patient:
      first(text, /^\s*(?:Patient|Pt|Name)\s*[:#]?\s*([A-Za-z][A-Za-z ,.'-]*?)(?:\s{2,}|\s+DOB\b|$)/im) ??
      first(text, /\bRE:\s*([A-Za-z][A-Za-z ,.'-]*?)(?:\s{2,}|\s*\(|$)/im) ??
      NOT_ON_FAX,
    dob: first(text, /\bDOB\s*[:#]?\s*([0-9OoIl]{1,2}[\/-][0-9OoIl]{1,2}[\/-][0-9OoIl]{2,4})/i) ?? NOT_ON_FAX,
    memberId: first(text, /\b(?:member|mbr)\.?\s*id\s*[:#]?\s*([A-Za-z0-9-]+)/i) ?? NOT_ON_FAX,
    cpt: first(text, /\bCPT\s*#?\s*:?\s*(\d{5})\b/i) ?? NOT_ON_FAX,
    exam: trace.exam ?? NOT_ON_FAX,
  };
}

export function officeLabel(trace: EvaluationTrace | null): string {
  if (!trace) {
    return 'the ordering office';
  }
  if (trace.officeName) {
    return trace.officeName;
  }
  if (trace.text.includes('Dr. Rowe')) {
    return "Dr. Rowe's office";
  }
  return 'the ordering office';
}

export function faxLines(text: string): string[] {
  return text.replace(/\r\n/g, '\n').split('\n');
}

export function citedLineNumbers(rows: CriterionRow[]): number[] {
  return rows.flatMap((row) => (row.line ? [row.line] : []));
}
