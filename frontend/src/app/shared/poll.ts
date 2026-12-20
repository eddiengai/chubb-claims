import { HttpContext, HttpContextToken } from '@angular/common/http';
import { DestroyRef, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, catchError, switchMap, timer } from 'rxjs';

/** Marks a request as background polling: the error interceptor won't show a snackbar for it. */
export const BACKGROUND_REQUEST = new HttpContextToken<boolean>(() => false);
export const backgroundContext = () => new HttpContext().set(BACKGROUND_REQUEST, true);

/**
 * Calls `source` now and every `intervalMs`, delivering each result to `next`.
 * A failed round is skipped (the last good value stays on screen) and polling carries on,
 * so a brief outage doesn't leave the page silently stale. Stops when the component is destroyed.
 * Must be called in an injection context (e.g. a constructor).
 */
export function poll<T>(source: () => Observable<T>, intervalMs: number, next: (value: T) => void): void {
  timer(0, intervalMs)
    .pipe(
      switchMap(() => source().pipe(catchError(() => EMPTY))),
      takeUntilDestroyed(inject(DestroyRef)),
    )
    .subscribe(next);
}
