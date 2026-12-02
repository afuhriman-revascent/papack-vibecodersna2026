import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { applyOverride, clearOverride } from './workflow';

export interface CriterionRow {
  ruleId: string;
  policy: string;
  section: string;
  effective: string;
  criterionId: string;
  sentence: string;
  status: string;
  quote: string | null;
  line: number | null;
  // Set only on the desk when staff override a line. The engine never sets these.
  originalStatus?: string;
  overriddenBy?: string;
  overriddenAt?: string;
  overrideNote?: string;
}

export interface Decision {
  kind: string;
  sentence: string;
}

export interface SampleSummary {
  id: string;
  title: string;
  patientId: string;
  demo: boolean;
  reply: string | null;
  // Verdict the rule engine gives this sample: Auth required, Auth not required or Cannot determine.
  status: string | null;
}

export interface EvaluationTrace {
  verdict: string;
  detail: string;
  ruleId: string | null;
  exam: string | null;
  outcome?: string | null;
  source: string;
  officeName: string | null;
  arrivedAt: string | null;
  patientId: string | null;
  text: string;
  criteria: CriterionRow[];
  checklist: CriterionRow[];
  decisions: Decision[];
}

export interface Delivery {
  id: string;
  trace: EvaluationTrace;
}

@Injectable({ providedIn: 'root' })
export class PackService {
  private readonly http = inject(HttpClient);
  readonly trace = signal<EvaluationTrace | null>(null);
  readonly deskStep = signal(0);
  readonly furthest = signal(0);
  // The sample order list, fetched once when the app starts so the desk has it right away.
  readonly sampleList = signal<SampleSummary[]>([]);
  private samplesRequested = false;

  preloadSamples(): void {
    if (this.samplesRequested) {
      return;
    }
    this.samplesRequested = true;
    this.samples().subscribe({
      next: (items) => this.sampleList.set(items),
      // Let the next caller try again.
      error: () => (this.samplesRequested = false),
    });
  }

  /** Staff mark one open line as handled. The stamp goes on the row and in the decisions. */
  override(criterionId: string, staff: string, note: string): void {
    this.trace.update((trace) => (trace ? applyOverride(trace, criterionId, staff, note) : trace));
  }

  clearOverride(criterionId: string): void {
    this.trace.update((trace) => (trace ? clearOverride(trace, criterionId) : trace));
  }

  samples() {
    return this.http.get<SampleSummary[]>('/api/samples');
  }

  sample(id: string) {
    return this.http.get<{ id: string; title: string; patientId: string; text: string }>(
      `/api/samples/${id}`,
    );
  }

  evaluate(
    text: string,
    patientId: string | null,
    source = 'paste',
    officeName?: string,
    textOrigin?: string,
    textNote?: string,
  ) {
    return this.http.post<EvaluationTrace>('/api/evaluations', {
      text,
      source,
      officeName,
      patientId,
      textOrigin,
      textNote,
    });
  }

  extract(file: File) {
    const body = new FormData();
    body.append('file', file);
    // origin is 'text-layer' for PDFs the desk can read directly, 'gemini' for scans Gemini read,
    // and 'tesseract' for scans local OCR read. note says why the backup was used.
    return this.http.post<{ text: string; origin: string; note: string | null }>('/api/extract', body);
  }

  rule(id: string) {
    return this.http.get(`/api/rules/${id}`, { responseType: 'text' });
  }

  storePrint(kind: 'gap' | 'packet', trace: EvaluationTrace) {
    return this.http.post(`/api/prints/${kind}`, trace, { responseType: 'text' });
  }

  deliveries() {
    return this.http.get<Delivery[]>('/api/deliveries');
  }

  priorStudies(patientId: string) {
    return this.http.get<{
      configured: boolean;
      patientName: string | null;
      studies: { id: string; started: string | null; description: string | null; modalities: string }[];
      error: string | null;
    }>(`/api/prior-studies?patient=${encodeURIComponent(patientId)}`);
  }
}
