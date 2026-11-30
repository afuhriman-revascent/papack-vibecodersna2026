import { Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { RouterLink } from '@angular/router';
import { Shell } from './shell';

@Component({
  selector: 'app-loop',
  imports: [Shell, MatButtonModule, RouterLink],
  templateUrl: './loop.html',
})
export class Loop {}
