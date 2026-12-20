import { Component, computed, inject, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { ClaimsApi } from '../../core/api';
import { AuthService } from '../../core/auth';
import { DemoUser } from '../../core/models';

/** Mock "Sign in as…" screen. In production this would be an Entra ID / OIDC redirect. */
@Component({
  selector: 'app-login',
  imports: [MatCardModule, MatListModule, MatIconModule],
  template: `
    <mat-card class="card">
      <mat-card-header>
        <mat-card-title>Sign in as…</mat-card-title>
        <mat-card-subtitle>Demo users. Authentication is mocked; permissions are enforced by the API.</mat-card-subtitle>
      </mat-card-header>
      <mat-card-content>
        @for (group of groups(); track group.title) {
          <h3>{{ group.title }}</h3>
          <mat-action-list>
            @for (user of group.users; track user.id) {
              <button mat-list-item (click)="auth.signIn(user)">
                <mat-icon matListItemIcon>{{ group.icon }}</mat-icon>
                <span matListItemTitle>{{ user.name }}</span>
                <span matListItemLine>{{ user.description }}</span>
              </button>
            }
          </mat-action-list>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .card { max-width: 560px; margin: 32px auto; }
    h3 { margin: 16px 0 0; font: var(--mat-sys-title-small); color: var(--mat-sys-on-surface-variant); }
  `,
})
export class Login {
  protected readonly auth = inject(AuthService);
  private readonly users = signal<DemoUser[]>([]);

  protected readonly groups = computed(() => [
    { title: 'Claimants', icon: 'person', users: this.users().filter((u) => u.role === 'Claimant') },
    { title: 'Claims officers', icon: 'badge', users: this.users().filter((u) => u.role === 'Officer') },
    { title: 'Claims managers', icon: 'monitoring', users: this.users().filter((u) => u.role === 'Manager') },
  ]);

  constructor() {
    inject(ClaimsApi).demoUsers().subscribe((users) => this.users.set(users));
  }
}
