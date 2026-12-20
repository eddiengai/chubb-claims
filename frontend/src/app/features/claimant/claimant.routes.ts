import { Routes } from '@angular/router';

export const CLAIMANT_ROUTES: Routes = [
  { path: '', loadComponent: () => import('./my-claims').then((m) => m.MyClaims) },
  { path: 'report', loadComponent: () => import('./report-claim').then((m) => m.ReportClaim) },
  { path: 'claims/:id', loadComponent: () => import('./claimant-claim-detail').then((m) => m.ClaimantClaimDetail) },
];
