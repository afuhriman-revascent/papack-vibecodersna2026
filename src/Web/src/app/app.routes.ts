import { Routes } from '@angular/router';
import { Desk } from './desk';
import { Gap } from './gap';
import { Loop } from './loop';
import { Packet } from './packet';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'loop' },
  { path: 'loop', component: Loop },
  { path: 'desk', component: Desk },
  { path: 'gap', component: Gap },
  { path: 'packet', component: Packet },
];
