import { Routes } from '@angular/router';

export const STAFF_ROUTES: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'claims' },
  { path: 'claims', loadComponent: () => import('./claims-queue').then((m) => m.ClaimsQueue) },
  { path: 'claims/:id', loadComponent: () => import('./staff-claim-detail').then((m) => m.StaffClaimDetail) },
  { path: 'dashboard', loadComponent: () => import('./dashboard').then((m) => m.Dashboard) },
];
