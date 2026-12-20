import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { MarketPipe } from '../../shared/market';
import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { switchMap, timer } from 'rxjs';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { ClaimsApi, ReportingApi } from '../../core/api';
import { OutstandingReserves, TeamWorkload } from '../../core/models';

const POLL_MS = 10_000;

/**
 * Team dashboard.
 *  - Outstanding reserves come from Claims.Worker's read model (built from Kafka events), so they are
 *    eventually consistent; we poll and show when the data was last updated.
 *  - Workload comes straight from Claims.Api (source of truth).
 */
@Component({
  selector: 'app-dashboard',
  imports: [MarketPipe, MoneyPipe, DatePipe, MatCardModule, MatIconModule, MatTableModule],
  template: `
    <h1>Team dashboard</h1>

    <h2>Outstanding liability by market</h2>
    <p class="muted">
      Sum of case reserves on open claims. Refreshes every {{ pollSeconds }}s.
      @if (reserves(); as r) {
        Last event processed {{ r.lastEventProcessedAt ? (r.lastEventProcessedAt | date: 'HH:mm:ss') : '—' }}.
      }
    </p>
    <div class="tiles">
      @for (m of reserves()?.markets ?? []; track m.market) {
        <mat-card class="tile">
          <div class="label">{{ m.market | market }}</div>
          <div class="value">{{ m.totalOutstandingReserve | money: m.currency : '1.0-0' }}</div>
          <div class="muted">{{ m.openClaimCount }} open claim{{ m.openClaimCount === 1 ? '' : 's' }}</div>
        </mat-card>
      } @empty {
        <p class="muted">No reporting data yet. Is Claims.Worker running?</p>
      }
    </div>
    <p class="muted small">Each market is totalled in its own currency; amounts are not converted or combined.</p>

    <h2>Workload and performance</h2>
    @if (workload(); as w) {
      <div class="tiles">
        <mat-card class="tile"><div class="label">Open claims</div><div class="value">{{ w.openTotal }}</div></mat-card>
        <mat-card class="tile"><div class="label">Waiting to be picked up</div><div class="value">{{ w.unassignedCount }}</div></mat-card>
      </div>
      <mat-card>
        <table mat-table [dataSource]="w.officers">
          <ng-container matColumnDef="name"><th mat-header-cell *matHeaderCellDef>Officer</th><td mat-cell *matCellDef="let o">{{ o.name }}</td></ng-container>
          <ng-container matColumnDef="underReview"><th mat-header-cell *matHeaderCellDef>Under review</th><td mat-cell *matCellDef="let o">{{ o.underReview }}</td></ng-container>
          <ng-container matColumnDef="infoRequested"><th mat-header-cell *matHeaderCellDef>Waiting on claimant</th><td mat-cell *matCellDef="let o">{{ o.infoRequested }}</td></ng-container>
          <ng-container matColumnDef="awaitingSettlement"><th mat-header-cell *matHeaderCellDef>To settle</th><td mat-cell *matCellDef="let o">{{ o.awaitingSettlement }}</td></ng-container>
          <ng-container matColumnDef="openTotal"><th mat-header-cell *matHeaderCellDef>Open total</th><td mat-cell *matCellDef="let o"><strong>{{ o.openTotal }}</strong></td></ng-container>
          <ng-container matColumnDef="closed"><th mat-header-cell *matHeaderCellDef>Closed (30 days)</th><td mat-cell *matCellDef="let o">{{ o.closedLast30Days }}</td></ng-container>
          <ng-container matColumnDef="avg"><th mat-header-cell *matHeaderCellDef>Avg days to decision</th><td mat-cell *matCellDef="let o">{{ o.avgDaysToDecision ?? '—' }}</td></ng-container>
          <tr mat-header-row *matHeaderRowDef="columns"></tr>
          <tr mat-row *matRowDef="let row; columns: columns"></tr>
        </table>
      </mat-card>
    }
  `,
  styles: `
    .tiles { display: flex; gap: 16px; flex-wrap: wrap; margin-bottom: 8px; }
    .tile { padding: 16px; min-width: 200px; }
    .label { color: var(--mat-sys-on-surface-variant); }
    .value { font: var(--mat-sys-headline-medium); margin: 4px 0; }
    .muted { color: var(--mat-sys-on-surface-variant); }
    .small { font-size: 12px; }
    h2 { margin-top: 24px; }
    table { width: 100%; }
  `,
})
export class Dashboard {
  private readonly api = inject(ClaimsApi);
  private readonly reporting = inject(ReportingApi);

  protected readonly pollSeconds = POLL_MS / 1000;
  protected readonly columns = ['name', 'underReview', 'infoRequested', 'awaitingSettlement', 'openTotal', 'closed', 'avg'];
  protected readonly reserves = signal<OutstandingReserves | null>(null);
  protected readonly workload = signal<TeamWorkload | null>(null);

  constructor() {
    const destroyRef = inject(DestroyRef);
    // Simple polling: right-sized for a dashboard where a few seconds of lag doesn't change decisions.
    timer(0, POLL_MS)
      .pipe(switchMap(() => this.reporting.outstandingReserves()), takeUntilDestroyed(destroyRef))
      .subscribe((r) => this.reserves.set(r));
    timer(0, POLL_MS)
      .pipe(switchMap(() => this.api.teamWorkload()), takeUntilDestroyed(destroyRef))
      .subscribe((w) => this.workload.set(w));
  }
}
