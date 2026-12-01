import { Component, input } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-shell',
  imports: [RouterLink, MatButtonModule],
  template: `
    <div class="pp-page">
      <header class="topbar no-print">
        <div class="brand">
          <span class="wordmark">PA Pack</span>
          <span class="facility">{{ facility() }}</span>
        </div>
        <nav>
          <a mat-button routerLink="/loop">The problem</a>
          <a mat-button routerLink="/office">Ordering office</a>
          <a mat-button routerLink="/desk">Desk</a>
        </nav>
      </header>
      <ng-content />
    </div>
  `,
})
export class Shell {
  readonly facility = input('Riverside Imaging Center');
}
