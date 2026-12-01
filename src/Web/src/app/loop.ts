import { Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Logo } from './logo';
import { Shell } from './shell';

@Component({
  selector: 'app-loop',
  imports: [Logo, Shell, MatButtonModule, RouterLink],
  templateUrl: './loop.html',
})
export class Loop {}
