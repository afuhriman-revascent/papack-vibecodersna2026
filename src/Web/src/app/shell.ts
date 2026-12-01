import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';

@Component({
  selector: 'app-shell',
  imports: [RouterLink],
  template: `
    <div class="pp-page">
      <header class="topbar no-print">
        <a class="brand" routerLink="/" aria-label="PA Pack home">
          <span class="wordmark">PA Pack</span>
          <span class="facility">{{ facility() }}</span>
        </a>
      </header>
      <ng-content />
    </div>
  `,
})
export class Shell {
  readonly facility = input('Riverside Imaging Center');
}
