import { afterNextRender, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { GapLetter } from './gap-letter';
import { PackService } from './pack.service';
import { Shell } from './shell';
import { officeLabel } from './workflow';

@Component({
  selector: 'app-gap',
  imports: [GapLetter, MatButtonModule, MatIconModule, RouterLink, Shell],
  templateUrl: './gap.html',
})
export class Gap {
  readonly pack = inject(PackService);
  private readonly route = inject(ActivatedRoute);
  readonly office = officeLabel(this.pack.trace());

  constructor() {
    afterNextRender(() => {
      if (this.route.snapshot.queryParamMap.get('print') === '1') {
        window.print();
      }
    });
  }

  print(): void {
    window.print();
  }
}
