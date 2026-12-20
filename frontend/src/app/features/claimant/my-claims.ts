import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { ClaimsApi, ReportingApi } from '../../core/api';
import { ClaimSummary, Notification } from '../../core/models';
import { StatusBadge } from '../../shared/shared';
import { poll } from '../../shared/poll';

/** Claim statuses (REST) and notifications (worker, fed by Kafka) refresh while the page is open. */
const REFRESH_MS = 10_000;

@Component({
  selector: 'app-my-claims',
  imports: [RouterLink, MoneyPipe, DatePipe, MatButtonModule, MatCardModule, MatIconModule, MatTableModule, StatusBadge],
  template: `
    <div class="header">
      <h1>My claims</h1>
      <a mat-flat-button routerLink="/claimant/report"><mat-icon>add</mat-icon> Report an incident</a>
    </div>

    <div class="layout">
      <mat-card>
        @if (claims().length === 0) {
          <mat-card-content><p>You have no claims yet.</p></mat-card-content>
        } @else {
          <table mat-table [dataSource]="claims()">
            <ng-container matColumnDef="claimNumber">
              <th mat-header-cell *matHeaderCellDef>Claim</th>
              <td mat-cell *matCellDef="let c"><a [routerLink]="['/claimant/claims', c.id]">{{ c.claimNumber }}</a></td>
            </ng-container>
            <ng-container matColumnDef="type">
              <th mat-header-cell *matHeaderCellDef>Type</th>
              <td mat-cell *matCellDef="let c">{{ c.type }}</td>
            </ng-container>
            <ng-container matColumnDef="incidentDate">
              <th mat-header-cell *matHeaderCellDef>Incident</th>
              <td mat-cell *matCellDef="let c">{{ c.incidentDate | date: 'd MMM y' }}</td>
            </ng-container>
            <ng-container matColumnDef="claimedAmount">
              <th mat-header-cell *matHeaderCellDef>Claimed</th>
              <td mat-cell *matCellDef="let c">{{ c.claimedAmount | money: c.currency }}</td>
            </ng-container>
            <ng-container matColumnDef="status">
              <th mat-header-cell *matHeaderCellDef>Status</th>
              <td mat-cell *matCellDef="let c"><app-status-badge [status]="c.status" /></td>
            </ng-container>
            <tr mat-header-row *matHeaderRowDef="columns"></tr>
            <tr mat-row *matRowDef="let row; columns: columns" [class.attention]="row.status === 'InfoRequested'"></tr>
          </table>
        }
      </mat-card>

      <mat-card>
        <mat-card-header><mat-card-title>Notifications</mat-card-title></mat-card-header>
        <mat-card-content>
          @for (n of notifications(); track n.id) {
            <div class="notification">
              <div>{{ n.message }}</div>
              <small>{{ n.createdAt | date: 'd MMM, HH:mm' }}</small>
            </div>
          } @empty {
            <p class="muted">No notifications yet.</p>
          }
          <p class="muted hint">Sent by the notification consumer (Claims.Worker) from Kafka events; may lag a few seconds.</p>
        </mat-card-content>
      </mat-card>
    </div>
  `,
  styles: `
    .header { display: flex; justify-content: space-between; align-items: center; }
    .layout { display: grid; grid-template-columns: 2fr 1fr; gap: 16px; align-items: start; }
    table { width: 100%; }
    tr.attention { background: #fff8e1; }
    .notification { padding: 8px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
    .notification small, .muted { color: var(--mat-sys-on-surface-variant); }
    .hint { font-size: 12px; margin-top: 12px; }
  `,
})
export class MyClaims {
  private readonly api = inject(ClaimsApi);
  private readonly reporting = inject(ReportingApi);

  protected readonly columns = ['claimNumber', 'type', 'incidentDate', 'claimedAmount', 'status'];
  protected readonly claims = signal<ClaimSummary[]>([]);
  protected readonly notifications = signal<Notification[]>([]);

  constructor() {
    poll(() => this.api.listClaims({}, true), REFRESH_MS, (c) => this.claims.set(c));
    poll(() => this.reporting.notifications(), REFRESH_MS, (n) => this.notifications.set(n));
  }
}
