import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

export interface OverrideResult {
  staff: string;
  note: string;
}

// The last name typed, so the coordinator does not retype it for every row.
const STAFF_KEY = 'papack.staffName';

@Component({
  selector: 'app-override-dialog',
  imports: [FormsModule, MatButtonModule, MatDialogModule, MatFormFieldModule, MatInputModule],
  template: `
    <h2 mat-dialog-title>Override with note</h2>
    <mat-dialog-content>
      <p>{{ data.sentence }}</p>
      <p class="pp-muted">Was {{ data.status }}. Your name, the time and the note go on the row and in the packet.</p>
      <mat-form-field appearance="outline" class="override-field">
        <mat-label>Staff name</mat-label>
        <input matInput [ngModel]="staff()" (ngModelChange)="staff.set($event)" maxlength="80" cdkFocusInitial />
      </mat-form-field>
      <mat-form-field appearance="outline" class="override-field">
        <mat-label>Note (why)</mat-label>
        <textarea matInput rows="3" [ngModel]="note()" (ngModelChange)="note.set($event)" maxlength="500"></textarea>
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>Cancel</button>
      <button mat-flat-button class="pp-btn-primary" [disabled]="!ready()" (click)="save()">Override</button>
    </mat-dialog-actions>
  `,
  styles: `
    .override-field {
      width: 100%;
    }
  `,
})
export class OverrideDialog {
  readonly data = inject<{ sentence: string; status: string }>(MAT_DIALOG_DATA);
  private readonly ref = inject<MatDialogRef<OverrideDialog, OverrideResult>>(MatDialogRef);
  readonly staff = signal(localStorage.getItem(STAFF_KEY) ?? '');
  readonly note = signal('');

  ready(): boolean {
    return this.staff().trim().length > 0 && this.note().trim().length > 0;
  }

  save(): void {
    if (!this.ready()) {
      return;
    }
    const staff = this.staff().trim();
    localStorage.setItem(STAFF_KEY, staff);
    this.ref.close({ staff, note: this.note().trim() });
  }
}
