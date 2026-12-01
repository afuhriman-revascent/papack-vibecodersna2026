import { Routes } from '@angular/router';
import { Desk } from './desk';
import { Gap } from './gap';
import { Loop } from './loop';
import { Office } from './office';
import { Packet } from './packet';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'loop' },
  { path: 'loop', component: Loop },
  { path: 'office', component: Office },
  { path: 'desk', component: Desk },
  { path: 'gap', component: Gap },
  { path: 'packet', component: Packet },
];
