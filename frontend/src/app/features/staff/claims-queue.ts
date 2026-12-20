import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { MarketPipe } from '../../shared/market';
import { Component, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { ClaimsApi } from '../../core/api';
import { AuthService } from '../../core/auth';
import { ClaimStatus, ClaimSummary } from '../../core/models';
import { StatusBadge, statusLabel } from '../../shared/shared';

/** The officer's work queue: new claims to pick up, and the claims they own. */
@Component({
  selector: 'app-claims-queue',
  imports: [MarketPipe, RouterLink, MoneyPipe, DatePipe, MatButtonToggleModule, MatCardModule, MatFormFieldModule, MatSelectModule, MatTableModule, StatusBadge],
  template: `
    <h1>Claims queue</h1>

    <div class="filters">
      <mat-button-toggle-group
        hideSingleSelectionIndicator
        aria-label="Filter by assignee"
        [value]="assignee()"
        (change)="assignee.set($event.value)"
      >
        @if (auth.role() === 'Officer') {
          <mat-button-toggle value="me">Assigned to me</mat-button-toggle>
        }
        <mat-button-toggle value="unassigned">Unassigned</mat-button-toggle>
        <mat-button-toggle value="all">All</mat-button-toggle>
      </mat-button-toggle-group>

      <mat-form-field appearance="outline" subscriptSizing="dynamic" class="status-filter">
        <mat-select
          aria-label="Filter by status"
          placeholder="All statuses"
          [value]="status()"
          (selectionChange)="status.set($event.value)"
        >
          <mat-option [value]="null">All statuses</mat-option>
          @for (s of statuses; track s) {
            <mat-option [value]="s">{{ label(s) }}</mat-option>
          }
        </mat-select>
      </mat-form-field>

      <span class="count">{{ claims().length }} claim{{ claims().length === 1 ? '' : 's' }}</span>
    </div>

    <mat-card>
      <table mat-table [dataSource]="claims()">
        <ng-container matColumnDef="claimNumber">
          <th mat-header-cell *matHeaderCellDef>Claim</th>
          <td mat-cell *matCellDef="let c"><a [routerLink]="['/staff/claims', c.id]">{{ c.claimNumber }}</a></td>
        </ng-container>
        <ng-container matColumnDef="claimant">
          <th mat-header-cell *matHeaderCellDef>Claimant</th>
          <td mat-cell *matCellDef="let c">{{ c.claimantName }}</td>
        </ng-container>
        <ng-container matColumnDef="type">
          <th mat-header-cell *matHeaderCellDef>Type / market</th>
          <td mat-cell *matCellDef="let c">{{ c.type }} · {{ c.market | market }}</td>
        </ng-container>
        <ng-container matColumnDef="reserve">
          <th mat-header-cell *matHeaderCellDef>Reserve</th>
          <td mat-cell *matCellDef="let c">{{ c.reserveAmount | money: c.currency }}</td>
        </ng-container>
        <ng-container matColumnDef="status">
          <th mat-header-cell *matHeaderCellDef>Status</th>
          <td mat-cell *matCellDef="let c"><app-status-badge [status]="c.status" /></td>
        </ng-container>
        <ng-container matColumnDef="officer">
          <th mat-header-cell *matHeaderCellDef>Officer</th>
          <td mat-cell *matCellDef="let c">{{ c.assignedOfficerName ?? '—' }}</td>
        </ng-container>
        <ng-container matColumnDef="updated">
          <th mat-header-cell *matHeaderCellDef>Last update</th>
          <td mat-cell *matCellDef="let c">{{ c.updatedAt | date: 'd MMM, HH:mm' }}</td>
        </ng-container>
        <tr mat-header-row *matHeaderRowDef="columns"></tr>
        <tr mat-row *matRowDef="let row; columns: columns"></tr>
        <tr class="mat-row" *matNoDataRow><td class="empty" [attr.colspan]="columns.length">No claims match these filters.</td></tr>
      </table>
    </mat-card>
  `,
  styles: `
    .filters { display: flex; gap: 12px; align-items: center; margin-bottom: 16px; flex-wrap: wrap; }
    /* Same 40px height for the toggle group and the outlined select, so the bar lines up. */
    mat-button-toggle-group { --mat-button-toggle-height: 40px; }
    .status-filter { width: 200px; --mat-form-field-container-height: 40px; --mat-form-field-container-vertical-padding: 8px; }
    .count { margin-left: auto; color: var(--mat-sys-on-surface-variant); }
    table { width: 100%; }
    .empty { padding: 16px; color: var(--mat-sys-on-surface-variant); }
  `,
})
export class ClaimsQueue {
  private readonly api = inject(ClaimsApi);
  protected readonly auth = inject(AuthService);

  protected readonly columns = ['claimNumber', 'claimant', 'type', 'reserve', 'status', 'officer', 'updated'];
  protected readonly statuses: ClaimStatus[] = ['Submitted', 'UnderReview', 'InfoRequested', 'Approved', 'Rejected', 'Settled'];
  protected readonly label = statusLabel;

  protected readonly assignee = signal(this.auth.role() === 'Officer' ? 'me' : 'all');
  protected readonly status = signal<ClaimStatus | null>(null);
  protected readonly claims = signal<ClaimSummary[]>([]);

  constructor() {
    // Re-query whenever a filter changes.
    effect(() =>
      this.api
        .listClaims({ assignee: this.assignee(), status: this.status() })
        .subscribe((c) => this.claims.set(c)),
    );
  }
}
