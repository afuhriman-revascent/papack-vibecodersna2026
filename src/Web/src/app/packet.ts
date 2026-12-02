import { afterNextRender, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { PackService } from './pack.service';
import { Shell } from './shell';
import { citedLineNumbers, faxLines, gapText, overrideStamp } from './workflow';

@Component({
  selector: 'app-packet',
  imports: [MatButtonModule, MatIconModule, RouterLink, Shell],
  templateUrl: './packet.html',
})
export class Packet {
  readonly pack = inject(PackService);
  private readonly route = inject(ActivatedRoute);
  private readonly citedLines = citedLineNumbers(this.pack.trace()?.criteria ?? []);
  readonly gapText = gapText;
  readonly overrideStamp = overrideStamp;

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

  lines(text: string): string[] {
    return faxLines(text);
  }

  cited(line: number): boolean {
    return this.citedLines.includes(line);
  }
}
