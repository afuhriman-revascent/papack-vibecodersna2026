import { Component, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Logo } from './logo';

/**
 * Page frame. The landing page passes hero and shows the large logo itself, so it has no top bar.
 * Every other page gets a slim bar with the compact logo in the upper left, linking home.
 */
@Component({
  selector: 'app-shell',
  imports: [Logo, RouterLink],
  template: `
    <div class="pp-page">
      @if (!hero()) {
        <header class="topbar no-print">
          <a class="brand" routerLink="/" aria-label="PA Pack home"><app-logo size="compact" /></a>
        </header>
      }
      <ng-content />
    </div>
  `,
})
export class Shell {
  readonly hero = input(false);
}
