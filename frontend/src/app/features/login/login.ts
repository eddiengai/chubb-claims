import { Component, computed, inject, signal } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatRippleModule } from '@angular/material/core';
import { ClaimsApi } from '../../core/api';
import { AuthService } from '../../core/auth';
import { DemoUser, UserRole } from '../../core/models';

/** Mock "Sign in as…" screen. In production this would be an Entra ID / OIDC redirect. */
@Component({
  selector: 'app-login',
  imports: [MatCardModule, MatIconModule, MatRippleModule],
  template: `
    <mat-card class="card">
      <div class="banner">
        <mat-icon class="banner-icon">verified_user</mat-icon>
        <div>
          <div class="banner-title">Claims Platform</div>
          <div class="banner-subtitle">Sign in as a demo user</div>
        </div>
      </div>

      <mat-card-content>
        <p class="note">
          <mat-icon>info</mat-icon>
          Authentication is mocked for this demo. Permissions are enforced by the API.
        </p>

        @for (group of groups(); track group.role) {
          <h3 [class]="'group role-' + group.role">{{ group.title }}</h3>
          <div class="users">
            @for (user of group.users; track user.id) {
              <button type="button" class="user" matRipple (click)="auth.signIn(user)">
                <span [class]="'avatar role-' + group.role">{{ initials(user.name) }}</span>
                <span class="text">
                  <span class="name">{{ user.name }}</span>
                  <span class="desc">{{ user.description }}</span>
                </span>
                <mat-icon class="chevron">chevron_right</mat-icon>
              </button>
            }
          </div>
        }
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .card { max-width: 560px; margin: 32px auto; overflow: hidden; padding: 0; }
    .banner {
      display: flex; align-items: center; gap: 12px; padding: 20px 24px;
      background: linear-gradient(135deg, #0d47a1, #1976d2); color: #fff;
    }
    .banner-icon { font-size: 36px; width: 36px; height: 36px; font-variation-settings: 'FILL' 1; }
    .banner-title { font: var(--mat-sys-title-large); }
    .banner-subtitle { opacity: 0.85; }

    mat-card-content { padding: 8px 24px 24px !important; }
    .note {
      display: flex; gap: 8px; align-items: center; margin: 16px 0 8px; padding: 8px 12px; border-radius: 8px;
      background: #e3f2fd; color: #0d47a1; font-size: 13px;
    }
    .note mat-icon { font-size: 18px; width: 18px; height: 18px; }

    .group { margin: 20px 0 8px; font: var(--mat-sys-label-large); text-transform: uppercase; letter-spacing: 0.06em; }
    .users { display: flex; flex-direction: column; gap: 6px; }
    .user {
      display: flex; align-items: center; gap: 14px; width: 100%; padding: 10px 12px; text-align: left;
      background: var(--mat-sys-surface); border: 1px solid var(--mat-sys-outline-variant); border-radius: 10px;
      cursor: pointer; font: inherit; color: inherit; position: relative; overflow: hidden;
      transition: border-color 120ms, box-shadow 120ms;
    }
    .user:hover, .user:focus-visible { border-color: #1976d2; box-shadow: 0 1px 4px rgba(13, 71, 161, 0.15); outline: none; }
    .avatar {
      display: grid; place-items: center; width: 40px; height: 40px; border-radius: 50%; flex-shrink: 0;
      font-weight: 600; font-size: 14px; color: #fff;
    }
    .text { display: flex; flex-direction: column; flex: 1; }
    .name { font-weight: 500; }
    .desc { font-size: 13px; color: var(--mat-sys-on-surface-variant); }
    .chevron { color: var(--mat-sys-on-surface-variant); }

    /* Role colours: used for the section heading and the avatar. */
    .group.role-Claimant { color: #1565c0; }
    .group.role-Officer { color: #00796b; }
    .group.role-Manager { color: #6a1b9a; }
    .avatar.role-Claimant { background: #1e88e5; }
    .avatar.role-Officer { background: #00897b; }
    .avatar.role-Manager { background: #8e24aa; }
  `,
})
export class Login {
  protected readonly auth = inject(AuthService);
  private readonly users = signal<DemoUser[]>([]);

  protected readonly groups = computed(() =>
    ([
      { role: 'Claimant', title: 'Claimants' },
      { role: 'Officer', title: 'Claims officers' },
      { role: 'Manager', title: 'Claims managers' },
    ] as { role: UserRole; title: string }[]).map((g) => ({
      ...g,
      users: this.users().filter((u) => u.role === g.role),
    })),
  );

  constructor() {
    inject(ClaimsApi).demoUsers().subscribe((users) => this.users.set(users));
  }

  protected initials(name: string): string {
    return name
      .split(' ')
      .map((part) => part[0])
      .slice(0, 2)
      .join('')
      .toUpperCase();
  }
}
