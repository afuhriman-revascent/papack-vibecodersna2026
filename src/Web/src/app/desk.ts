import { HttpErrorResponse } from '@angular/common/http';
import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatStepperModule } from '@angular/material/stepper';
import { MatTableModule } from '@angular/material/table';
import { Router, RouterLink } from '@angular/router';
import { interval } from 'rxjs';
import { CriterionRow, PackService, SampleSummary } from './pack.service';
import { OverrideDialog, OverrideResult } from './override-dialog';
import { RuleDialog } from './rule-dialog';
import { Shell } from './shell';
import { GapLetter } from './gap-letter';
import {
  canOverride,
  chipClass,
  citedLineNumbers,
  faxLines,
  gapText,
  isUnknown,
  officeLabel,
  overrideStamp,
  statusLabel,
  verdictChipClass,
} from './workflow';

// The two demo orders. They lead the order list on the Fax step and are tagged DEMO.
const DEMO_ORDERS = ['rowe-lumbar', 'screening-mammo'];

@Component({
  selector: 'app-desk',
  imports: [
    FormsModule,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatStepperModule,
    MatTableModule,
    RouterLink,
    GapLetter,
    Shell,
  ],
  templateUrl: './desk.html',
})
export class Desk {
  private readonly pack = inject(PackService);
  private readonly snack = inject(MatSnackBar);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);
  private primed = false;
  private lastDelivery = '';

  readonly text = signal('');
  readonly patientId = signal<string | null>(null);
  readonly busy = signal(false);
  readonly scanning = signal(false);
  readonly columns = ['ruleId', 'section', 'sentence', 'status', 'line', 'quote'];
  readonly studyColumns = ['started', 'modalities', 'description', 'id'];
  readonly studies = signal<
    { id: string; started: string | null; description: string | null; modalities: string }[]
  >([]);
  readonly patientName = signal<string | null>(null);
  // The two demo orders lead the list.
  readonly others = computed<SampleSummary[]>(() => {
    const items = this.pack.sampleList();
    const demos = DEMO_ORDERS.flatMap((id) => items.filter((item) => item.id === id));
    return [...demos, ...items.filter((item) => !DEMO_ORDERS.includes(item.id))];
  });
  readonly selectedOther = signal<string | null>(null);
  readonly selectedSample = computed(() => this.others().find((item) => item.id === this.selectedOther()) ?? null);
  readonly trace = this.pack.trace;
  readonly step = this.pack.deskStep;
  readonly chipClass = chipClass;
  readonly statusLabel = statusLabel;
  readonly gapText = gapText;
  readonly isUnknown = isUnknown;
  readonly faxLines = faxLines;
  readonly isDemo = (id: string) => DEMO_ORDERS.includes(id);
  readonly canOverride = canOverride;
  readonly overrideStamp = overrideStamp;

  readonly office = computed(() => officeLabel(this.trace()));
  readonly gaps = computed(() => this.trace()?.checklist.length ?? 0);
  readonly overrides = computed(() => (this.trace()?.criteria ?? []).filter((row) => !!row.overriddenBy));
  readonly citedLines = computed(() => citedLineNumbers(this.trace()?.criteria ?? []));
  readonly guidance = computed(() => {
    const trace = this.trace();
    const gaps = this.gaps();
    switch (this.step()) {
      case 0:
        if (this.scanning()) {
          return 'Reading the scan. This can take a few seconds.';
        }
        return 'Load the fax on the desk, or paste the one in front of you.';
      case 1:
        if (!trace?.ruleId) {
          return 'No rule is on file for this exam.';
        }
        if (gaps === 0) {
          return 'Nothing is missing. Next, show where each line is cited.';
        }
        return `${gaps} item${gaps === 1 ? '' : 's'} to ask ${this.office()} before this can go to the payer.`;
      case 2:
        if (gaps === 0) {
          return 'No gap request is needed. Continue to the citations.';
        }
        return `Print this for ${this.office()}. A phone call fills it, not a denial cycle.`;
      case 3:
        return 'Each row names the rule, the section, and the fax line it used.';
      default:
        return trace?.ruleId
          ? 'Print the packet the payer receives.'
          : 'There is no packet until a rule is on file.';
    }
  });

  constructor() {
    const existing = this.trace();
    if (existing) {
      this.text.set(existing.text);
      this.patientId.set(existing.patientId);
    }

    interval(4000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.pollDeliveries());
    // Already loaded at startup. This only fetches again if that request failed.
    this.pack.preloadSamples();
  }

  passed(index: number): boolean {
    return this.pack.furthest() > index;
  }

  go(index: number): void {
    this.pack.furthest.update((current) => Math.max(current, index));
    // The linear stepper ignores a new index until the previous step is marked
    // complete, which happens on the next turn.
    setTimeout(() => this.pack.deskStep.set(index));
  }

  pickOther(id: string): void {
    this.selectedOther.set(id);
    this.load(id);
  }

  // Same colors as the verdict chip on the Gaps step.
  verdictChip(verdict: string): string {
    return verdictChipClass(verdict);
  }

  load(id: string): void {
    this.busy.set(true);
    this.pack.sample(id).subscribe({
      next: (sample) => {
        this.text.set(sample.text);
        this.patientId.set(sample.patientId);
        this.evaluate(sample.text, sample.patientId);
      },
      error: () => this.fail('The sample fax did not load.'),
    });
  }

  onFile(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) {
      return;
    }

    if (file.name.endsWith('.txt') || file.type.startsWith('text/')) {
      file.text().then((text) => {
        this.text.set(text);
        this.patientId.set(null);
        this.evaluate(text, null);
      });
      return;
    }

    this.busy.set(true);
    this.scanning.set(true);
    this.pack.extract(file).subscribe({
      next: (result) => {
        // The popup stays up until the checklist is ready (evaluate clears it).
        this.text.set(result.text);
        this.patientId.set(null);
        this.evaluate(result.text, null, result.origin, result.note ?? undefined);
      },
      error: (error: HttpErrorResponse) => {
        this.scanning.set(false);
        this.fail(error.error?.error ?? 'This file could not be read. Paste the text.');
      },
    });
  }

  readFax(): void {
    const text = this.text().trim();
    if (!text) {
      this.snack.open('Paste a fax or load a sample first.', 'Close', { duration: 4000 });
      return;
    }
    this.evaluate(text, this.patientId());
  }

  openRule(): void {
    const id = this.trace()?.ruleId;
    if (!id) {
      this.snack.open('No rule is on file.', 'Close', { duration: 4000 });
      return;
    }

    this.pack.rule(id).subscribe((json) => {
      this.dialog.open(RuleDialog, { data: { id, json }, width: '720px' });
    });
  }

  priorStudies(): void {
    const patient = this.patientId() ?? 'siimjean';
    this.pack.priorStudies(patient).subscribe((result) => {
      if (!result.configured || result.error) {
        this.snack.open(result.error ?? 'SIIM_API_KEY is not set.', 'Close', { duration: 5000 });
        this.studies.set([]);
        this.patientName.set(null);
        return;
      }

      this.patientName.set(result.patientName);
      this.studies.set(result.studies);
    });
  }

  override(row: CriterionRow): void {
    this.dialog
      .open<OverrideDialog, { sentence: string; status: string }, OverrideResult>(OverrideDialog, {
        data: { sentence: row.sentence, status: statusLabel(row.status) },
        width: '480px',
      })
      .afterClosed()
      .subscribe((result) => {
        if (result) {
          this.pack.override(row.criterionId, result.staff, result.note);
        }
      });
  }

  clearOverride(row: CriterionRow): void {
    this.pack.clearOverride(row.criterionId);
  }

  gap(): void {
    this.openPrint('gap');
  }

  packet(): void {
    this.openPrint('packet');
  }

  verdictClass(): string {
    const verdict = this.trace()?.verdict;
    if (verdict === 'Auth not required') {
      return 'banner banner--ready';
    }
    if (verdict === 'Auth required') {
      return 'banner banner--hold';
    }
    return 'banner banner--alert';
  }

  private evaluate(text: string, patientId: string | null, textOrigin?: string, textNote?: string): void {
    this.busy.set(true);
    this.studies.set([]);
    this.patientName.set(null);
    this.pack.evaluate(text, patientId, 'paste', undefined, textOrigin, textNote).subscribe({
      next: (trace) => {
        this.pack.trace.set({ ...trace, patientId: patientId ?? trace.patientId });
        this.busy.set(false);
        this.scanning.set(false);
        this.pack.furthest.set(0);
        this.go(1);
      },
      error: (error: HttpErrorResponse) => this.fail(error.error?.error ?? 'The fax could not be read.'),
    });
  }

  private openPrint(kind: 'gap' | 'packet'): void {
    const trace = this.trace();
    if (!trace) {
      this.snack.open('Load a fax first.', 'Close', { duration: 4000 });
      return;
    }

    this.pack.storePrint(kind, trace).subscribe();
    void this.router.navigate([kind === 'gap' ? '/gap' : '/packet'], { queryParams: { print: '1' } });
  }

  private pollDeliveries(): void {
    this.pack.deliveries().subscribe((items) => {
      const latest = items[0];
      if (!this.primed) {
        this.primed = true;
        this.lastDelivery = latest?.id ?? '';
        return;
      }

      if (!latest || latest.id === this.lastDelivery) {
        return;
      }

      this.lastDelivery = latest.id;
      this.text.set(latest.trace.text);
      this.patientId.set(latest.trace.patientId);
      this.pack.trace.set(latest.trace);
      this.pack.furthest.set(0);
      this.go(1);
      const from = latest.trace.officeName ?? 'the ordering office';
      const label = latest.trace.source === 'office' ? 'Order' : 'Print delivery';
      this.snack.open(`${label} from ${from}. The fax is read.`, 'Close', { duration: 5000 });
    });
  }

  private fail(message: string): void {
    this.busy.set(false);
    this.scanning.set(false);
    this.snack.open(message, 'Close', { duration: 5000 });
  }
}
