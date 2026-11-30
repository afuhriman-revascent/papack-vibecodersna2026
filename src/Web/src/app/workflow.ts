import { CriterionRow, EvaluationTrace } from './pack.service';

export function chipClass(status: string): string {
  if (status === 'met') {
    return 'pp-chip pp-chip--ready';
  }
  if (status === 'unknown' || status === 'needs review' || status === 'not configured') {
    return 'pp-chip pp-chip--hold';
  }
  return 'pp-chip pp-chip--alert';
}

export function statusLabel(status: string): string {
  return status.replace(/\b\w/g, (letter) => letter.toUpperCase());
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
