import { Component, input } from '@angular/core';

/** The PA Pack mark and wordmark. "hero" on the landing page, "compact" in the top bar. */
@Component({
  selector: 'app-logo',
  host: {
    class: 'logo',
    '[class.logo--hero]': "size() === 'hero'",
    '[class.logo--compact]': "size() === 'compact'",
  },
  template: `
    <svg class="logo-mark" viewBox="0 0 40 40" aria-hidden="true" focusable="false">
      <defs>
        <linearGradient id="pp-logo-gradient" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stop-color="#0d9b8e" />
          <stop offset="1" stop-color="#08564f" />
        </linearGradient>
      </defs>
      <rect width="40" height="40" rx="11" fill="url(#pp-logo-gradient)" />
      <path d="M13 9.5h9.5l6.5 6.5v14.5a2 2 0 0 1-2 2H13a2 2 0 0 1-2-2v-19a2 2 0 0 1 2-2z" fill="#ffffff" />
      <path d="M22.5 9.5V16H29" fill="none" stroke="#bfe6e1" stroke-width="1.6" stroke-linejoin="round" />
      <path d="M15 23.5l3.4 3.4 6.6-6.8" fill="none" stroke="#08756a" stroke-width="2.6" stroke-linecap="round" stroke-linejoin="round" />
    </svg>
    <span class="logo-word" aria-label="PA Pack"><span class="logo-pa">PA</span><span class="logo-pack">Pack</span></span>
  `,
})
export class Logo {
  readonly size = input<'hero' | 'compact'>('compact');
}
