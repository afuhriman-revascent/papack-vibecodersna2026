import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSnackBar } from '@angular/material/snack-bar';
import { MatStepperModule } from '@angular/material/stepper';
import { RouterLink } from '@angular/router';
import { EvaluationTrace, PackService, SampleSummary } from './pack.service';
import { Shell } from './shell';
import { chipClass, gapText, isUnknown, statusLabel } from './workflow';

interface Story {
  id: string;
  office: string;
  eyebrow: string;
  meta: string;
  reply?: string;
}

@Component({
  selector: 'app-office',
  imports: [Shell, MatButtonModule, MatStepperModule, MatProgressSpinnerModule, RouterLink],
  templateUrl: './office.html',
})
export class Office {
  private readonly pack = inject(PackService);
  private readonly snack = inject(MatSnackBar);

  readonly stories: Story[] = [
    {
      id: 'rowe-lumbar',
      office: 'Rowe Orthopedics',
      eyebrow: 'Same-day ask',
      meta: 'Two blocking gaps and one unknown. The reply closes them.',
      reply: 'rowe-lumbar-reply',
    },
    {
      id: 'rowe-lumbar-medicare',
      office: 'Rowe Orthopedics',
      eyebrow: 'Payer rule',
      meta: 'Names Medicare, so the commercial red-flag ask does not apply.',
    },
    {
      id: 'knee-0847',
      office: 'Ashby Falls Orthopedics',
      eyebrow: 'Three gaps',
      meta: 'NPI, laterality, and conservative care. The reply closes them.',
      reply: 'knee-0847-reply',
    },
  ];

  readonly catalog = signal<SampleSummary[]>([]);
  readonly facility = signal('Rowe Orthopedics');
  readonly replyId = signal<string | null>(null);
  readonly step = signal(0);
  readonly furthest = signal(0);
  readonly busy = signal(false);
  readonly patientId = signal<string | null>(null);
  readonly trace = this.pack.trace;
  readonly chipClass = chipClass;
  readonly statusLabel = statusLabel;
  readonly gapText = gapText;
  readonly isUnknown = isUnknown;

  readonly gaps = computed(() => this.trace()?.checklist.length ?? 0);
  readonly outcome = computed(() => {
    const trace = this.trace();
    if (!trace?.ruleId) {
      return 'No rule is on file for this order.';
    }
    const waiting = trace.checklist.map((item) => item.sentence.replace(/\.$/, ''));
    if (waiting.length === 0) {
      return trace.verdict === 'Auth not required'
        ? 'The imaging center can schedule this exam.'
        : 'The imaging center has a packet.';
    }
    return `The imaging center is still waiting on ${waiting.join('; ')}.`;
  });
  readonly guidance = computed(() => {
    switch (this.step()) {
      case 0:
        return 'Choose the order the office is sending.';
      case 1:
        if (!this.trace()?.ruleId) {
          return 'No rule is on file for this exam.';
        }
        if (this.gaps() === 0) {
          return 'The imaging center can schedule or submit this.';
        }
        return `Tell the imaging center these ${this.gaps()} item${this.gaps() === 1 ? '' : 's'}.`;
      case 2:
        return this.replyId() && this.gaps() > 0
          ? 'Send the reply the imaging center asked for.'
          : 'No reply is needed.';
      default:
        return this.outcome();
    }
  });

  constructor() {
    this.pack.samples().subscribe((items) => this.catalog.set(items));
  }

  title(id: string): string {
    return this.catalog().find((item) => item.id === id)?.title ?? id;
  }

  passed(index: number): boolean {
    return this.furthest() > index;
  }

  go(index: number): void {
    this.furthest.update((current) => Math.max(current, index));
    setTimeout(() => this.step.set(index));
  }

  choose(story: Story): void {
    this.facility.set(story.office);
    this.replyId.set(this.catalog().find((item) => item.id === story.id)?.reply ?? story.reply ?? null);
    this.busy.set(true);
    this.pack.sample(story.id).subscribe({
      next: (sample) => {
        this.patientId.set(sample.patientId);
        this.evaluate(sample.text, sample.patientId, 1);
      },
      error: () => this.fail('The order did not load.'),
    });
  }

  sendReply(): void {
    const reply = this.replyId();
    if (!reply) {
      this.go(3);
      return;
    }

    this.busy.set(true);
    this.pack.sample(reply).subscribe({
      next: (sample) => {
        this.patientId.set(sample.patientId);
        this.evaluate(sample.text, sample.patientId, 3);
      },
      error: () => this.fail('The reply did not load.'),
    });
  }

  private evaluate(text: string, patientId: string | null, nextStep: number): void {
    this.busy.set(true);
    this.pack.evaluate(text, patientId, 'office', this.facility()).subscribe({
      next: (trace) => {
        this.rememberForImaging({ ...trace, patientId: patientId ?? trace.patientId, officeName: this.facility() });
        this.busy.set(false);
        this.furthest.set(0);
        this.go(nextStep);
      },
      error: (error: HttpErrorResponse) => this.fail(error.error?.error ?? 'The order could not be read.'),
    });
  }

  private rememberForImaging(trace: EvaluationTrace): void {
    this.pack.trace.set(trace);
    this.pack.furthest.set(0);
    setTimeout(() => {
      this.pack.furthest.update((current) => Math.max(current, 1));
      this.pack.deskStep.set(1);
    });
  }

  private fail(message: string): void {
    this.busy.set(false);
    this.snack.open(message, 'Close', { duration: 5000 });
  }
}
