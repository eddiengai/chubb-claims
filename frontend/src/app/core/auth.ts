import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { CanMatchFn, Router } from '@angular/router';
import { MatSnackBar } from '@angular/material/snack-bar';
import { catchError, throwError } from 'rxjs';
import { BACKGROUND_REQUEST } from '../shared/poll';
import { DemoUser, UserRole } from './models';

const STORAGE_KEY = 'claims.user';

/**
 * Mock authentication: the signed-in demo user is kept in a signal (and localStorage so a refresh
 * keeps you signed in). The API does the real authorisation based on the X-User-Id header.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly router = inject(Router);
  private readonly current = signal<DemoUser | null>(this.restore());

  readonly user = this.current.asReadonly();
  readonly role = computed(() => this.current()?.role ?? null);
  readonly isStaff = computed(() => this.role() === 'Officer' || this.role() === 'Manager');

  signIn(user: DemoUser): void {
    this.current.set(user);
    localStorage.setItem(STORAGE_KEY, JSON.stringify(user));
    this.router.navigateByUrl(homeFor(user.role));
  }

  signOut(): void {
    this.current.set(null);
    localStorage.removeItem(STORAGE_KEY);
    this.router.navigateByUrl('/login');
  }

  private restore(): DemoUser | null {
    try {
      return JSON.parse(localStorage.getItem(STORAGE_KEY) ?? 'null');
    } catch {
      return null;
    }
  }
}

export function homeFor(role: UserRole): string {
  return role === 'Claimant' ? '/claimant' : role === 'Manager' ? '/staff/dashboard' : '/staff/claims';
}

/** Adds the mock identity header to API calls, and shows ProblemDetails errors in a snackbar. */
export const userHeaderInterceptor: HttpInterceptorFn = (req, next) => {
  const auth = inject(AuthService);
  const snackBar = inject(MatSnackBar);
  const user = auth.user();
  const request = user ? req.clone({ setHeaders: { 'X-User-Id': user.id } }) : req;

  return next(request).pipe(
    catchError((error: HttpErrorResponse) => {
      if (error.status === 401) auth.signOut();
      const problem = error.error;
      const message =
        problem?.detail ??
        (problem?.errors ? Object.values(problem.errors).flat().join(' ') : null) ??
        problem?.title ??
        'Something went wrong. Please try again.';
      if (!req.context.get(BACKGROUND_REQUEST)) snackBar.open(message, 'Dismiss', { duration: 6000 });
      return throwError(() => error);
    }),
  );
};

/**
 * Route guard: only lets users with one of the given roles load a feature area.
 * This is for user experience only; the API enforces the real permissions.
 */
export function roleGuard(...roles: UserRole[]): CanMatchFn {
  return () => {
    const auth = inject(AuthService);
    const role = auth.role();
    return role !== null && roles.includes(role) ? true : inject(Router).parseUrl('/login');
  };
}

/** Sends "/" to the right home page for the signed-in user. */
export const homeRedirect: CanMatchFn = () => {
  const role = inject(AuthService).role();
  return inject(Router).parseUrl(role ? homeFor(role) : '/login');
};
