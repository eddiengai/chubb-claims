import { Routes } from '@angular/router';
import { homeRedirect, roleGuard } from './core/auth';

/**
 * One Angular app, two user types: each user type gets its own lazy-loaded feature area,
 * guarded by role. A claimant never downloads the staff code, and vice versa.
 */
export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./features/login/login').then((m) => m.Login) },
  {
    path: 'claimant',
    canMatch: [roleGuard('Claimant')],
    loadChildren: () => import('./features/claimant/claimant.routes').then((m) => m.CLAIMANT_ROUTES),
  },
  {
    path: 'staff',
    canMatch: [roleGuard('Officer', 'Manager')],
    loadChildren: () => import('./features/staff/staff.routes').then((m) => m.STAFF_ROUTES),
  },
  { path: '**', canMatch: [homeRedirect], children: [] },
];
