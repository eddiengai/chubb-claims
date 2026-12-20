import { Component, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatToolbarModule } from '@angular/material/toolbar';
import { AuthService } from './core/auth';

/** App shell: toolbar with role-specific navigation. */
@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatToolbarModule, MatButtonModule, MatIconModule],
  template: `
    <mat-toolbar color="primary" class="toolbar">
      <img class="logo" src="favicon.svg" alt="" />
      <span class="brand">Claims Platform</span>

      @if (auth.user(); as user) {
        <nav>
          @if (user.role === 'Claimant') {
            <a mat-button routerLink="/claimant" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">My claims</a>
            <a mat-button routerLink="/claimant/report" routerLinkActive="active">Report incident</a>
          } @else {
            <a mat-button routerLink="/staff/claims" routerLinkActive="active">Claims queue</a>
            <a mat-button routerLink="/staff/dashboard" routerLinkActive="active">Team dashboard</a>
          }
        </nav>
        <span class="spacer"></span>
        <span class="who">{{ user.name }} · {{ user.role }}</span>
        <button mat-button (click)="auth.signOut()"><mat-icon>logout</mat-icon> Switch user</button>
      }
    </mat-toolbar>

    <main>
      <router-outlet />
    </main>
  `,
  styles: `
    .toolbar { position: sticky; top: 0; z-index: 10; gap: 8px; }
    .logo { width: 28px; height: 28px; }
    .brand { font-weight: 500; margin-right: 16px; }
    nav a.active { background: rgba(0, 0, 0, 0.08); }
    .spacer { flex: 1; }
    .who { font-size: 14px; margin-right: 8px; }
    main { max-width: 1200px; margin: 0 auto; padding: 24px 16px; }
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
}
