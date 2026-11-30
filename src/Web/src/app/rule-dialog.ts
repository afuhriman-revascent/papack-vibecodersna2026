import { Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';

@Component({
  selector: 'app-rule-dialog',
  imports: [MatDialogModule, MatButtonModule],
  template: `
    <h2 mat-dialog-title>{{ data.id }}</h2>
    <mat-dialog-content>
      <pre class="pp-hl7">{{ data.json }}</pre>
    </mat-dialog-content>
    <mat-dialog-actions>
      <button mat-button mat-dialog-close>Close</button>
    </mat-dialog-actions>
  `,
})
export class RuleDialog {
  readonly data = inject<{ id: string; json: string }>(MAT_DIALOG_DATA);
}
