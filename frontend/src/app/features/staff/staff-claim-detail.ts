import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { MarketPipe } from '../../shared/market';
import { Component, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSnackBar } from '@angular/material/snack-bar';
import { ClaimsApi } from '../../core/api';
import { ClaimDetail } from '../../core/models';
import { ClaimTimeline, StatusBadge } from '../../shared/shared';

type Panel = 'requestInfo' | 'approve' | 'reject' | 'adjustReserve' | null;

/**
 * Officer view of a claim. Buttons are driven by `allowedActions` from the API, so the UI never
 * offers an action the backend would refuse (the backend still checks every request).
 */
@Component({
  selector: 'app-staff-claim-detail',
  imports: [MarketPipe, RouterLink, MoneyPipe, DatePipe, FormsModule, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule, StatusBadge, ClaimTimeline],
  template: `
    <a mat-button routerLink="/staff/claims"><mat-icon>arrow_back</mat-icon> Claims queue</a>

    @if (claim(); as c) {
      <div class="title">
        <h1>{{ c.claimNumber }}</h1>
        <app-status-badge [status]="c.status" />
      </div>

      <mat-card class="actions-card">
        <mat-card-content>
          <div class="actions">
            @if (can('pickup')) {
              <button mat-flat-button (click)="run(api.pickUp(c.id), 'Claim picked up')"><mat-icon>assignment_ind</mat-icon> Pick up</button>
            }
            @if (can('requestInfo')) {
              <button mat-stroked-button (click)="open('requestInfo')"><mat-icon>help</mat-icon> Request info</button>
            }
            @if (can('approve')) {
              <button mat-flat-button (click)="openApprove(c)"><mat-icon>check_circle</mat-icon> Approve</button>
            }
            @if (can('reject')) {
              <button mat-stroked-button (click)="open('reject')"><mat-icon>cancel</mat-icon> Reject</button>
            }
            @if (can('adjustReserve')) {
              <button mat-stroked-button (click)="openReserve(c)"><mat-icon>price_change</mat-icon> Adjust reserve</button>
            }
            @if (can('settle')) {
              <button mat-flat-button (click)="run(api.settle(c.id), 'Claim settled')"><mat-icon>payments</mat-icon> Mark as settled</button>
            }
            @if (c.allowedActions.length === 0) {
              <span class="muted">
                @if (c.status === 'Settled' || c.status === 'Rejected') { This claim is closed. }
                @else if (c.status === 'InfoRequested') { Waiting for the claimant to respond. }
                @else { No actions available to you on this claim{{ c.assignedOfficerName ? ' (assigned to ' + c.assignedOfficerName + ')' : '' }}. }
              </span>
            }
          </div>

          @switch (panel()) {
            @case ('requestInfo') {
              <div class="panel">
                <mat-form-field class="full"><mat-label>Question for the claimant</mat-label>
                  <textarea matInput rows="2" [(ngModel)]="text"></textarea></mat-form-field>
                <button mat-flat-button [disabled]="text().trim().length < 3" (click)="run(api.requestInfo(c.id, text()), 'Information requested')">Send request</button>
                <button mat-button (click)="open(null)">Cancel</button>
              </div>
            }
            @case ('approve') {
              <div class="panel">
                <mat-form-field><mat-label>Approved amount</mat-label>
                  <input matInput type="number" [(ngModel)]="amount" /><span matTextSuffix>{{ c.currency }}</span>
                  <mat-hint>Coverage limit {{ c.coverageLimit | money: c.currency }}</mat-hint></mat-form-field>
                <mat-form-field class="grow"><mat-label>Note (optional)</mat-label><input matInput [(ngModel)]="text" /></mat-form-field>
                <button mat-flat-button [disabled]="amount() <= 0" (click)="run(api.approve(c.id, amount(), text() || null), 'Claim approved')">Approve</button>
                <button mat-button (click)="open(null)">Cancel</button>
              </div>
            }
            @case ('reject') {
              <div class="panel">
                <mat-form-field class="full"><mat-label>Reason for rejection</mat-label>
                  <textarea matInput rows="2" [(ngModel)]="text"></textarea></mat-form-field>
                <button mat-flat-button [disabled]="text().trim().length < 3" (click)="run(api.reject(c.id, text()), 'Claim rejected')">Reject claim</button>
                <button mat-button (click)="open(null)">Cancel</button>
              </div>
            }
            @case ('adjustReserve') {
              <div class="panel">
                <mat-form-field><mat-label>New reserve</mat-label>
                  <input matInput type="number" [(ngModel)]="amount" /><span matTextSuffix>{{ c.currency }}</span></mat-form-field>
                <mat-form-field class="grow"><mat-label>Reason</mat-label><input matInput [(ngModel)]="text" /></mat-form-field>
                <button mat-flat-button [disabled]="amount() < 0 || text().trim().length < 3" (click)="run(api.adjustReserve(c.id, amount(), text()), 'Reserve updated')">Save reserve</button>
                <button mat-button (click)="open(null)">Cancel</button>
              </div>
            }
          }
        </mat-card-content>
      </mat-card>

      <div class="grid">
        <mat-card>
          <mat-card-header><mat-card-title>Claim</mat-card-title></mat-card-header>
          <mat-card-content>
            <dl>
              <dt>Claimant</dt><dd>{{ c.claimantName }}</dd>
              <dt>Policy</dt><dd>{{ c.policyNumber }} · {{ c.type }} · {{ c.market | market }}</dd>
              <dt>Coverage limit</dt><dd>{{ c.coverageLimit | money: c.currency }}</dd>
              <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
              <dt>Description</dt><dd>{{ c.description }}</dd>
              <dt>Claimed</dt><dd>{{ c.claimedAmount | money: c.currency }}</dd>
              <dt>Case reserve</dt><dd><strong>{{ c.reserveAmount | money: c.currency }}</strong></dd>
              @if (c.approvedAmount !== null && c.approvedAmount !== undefined) {
                <dt>Approved</dt><dd>{{ c.approvedAmount | money: c.currency }}</dd>
              }
              @if (c.decisionReason) { <dt>Decision notes</dt><dd>{{ c.decisionReason }}</dd> }
              <dt>Officer</dt><dd>{{ c.assignedOfficerName ?? 'Unassigned' }}</dd>
            </dl>
          </mat-card-content>
        </mat-card>

        <div class="column">
          <mat-card>
            <mat-card-header><mat-card-title>Timeline</mat-card-title></mat-card-header>
            <mat-card-content><app-claim-timeline [claim]="c" /></mat-card-content>
          </mat-card>

          @if (c.infoRequests.length) {
            <mat-card>
              <mat-card-header><mat-card-title>Information requests</mat-card-title></mat-card-header>
              <mat-card-content>
                @for (r of c.infoRequests; track r.id) {
                  <div class="qa">
                    <div><strong>Q:</strong> {{ r.question }} <small>({{ r.requestedAt | date: 'd MMM, HH:mm' }})</small></div>
                    <div><strong>A:</strong> {{ r.response ?? 'Awaiting response…' }}</div>
                  </div>
                }
              </mat-card-content>
            </mat-card>
          }
        </div>
      </div>
    }
  `,
  styles: `
    .title { display: flex; align-items: center; gap: 12px; }
    .actions { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .panel { display: flex; gap: 12px; align-items: flex-start; flex-wrap: wrap; margin-top: 16px; }
    .full { width: 100%; } .grow { flex: 1; min-width: 240px; }
    .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-top: 16px; align-items: start; }
    .column { display: flex; flex-direction: column; gap: 16px; }
    dl { display: grid; grid-template-columns: 130px 1fr; gap: 6px 12px; margin: 0; }
    dt, .muted, small { color: var(--mat-sys-on-surface-variant); }
    dd { margin: 0; }
    .qa { padding: 6px 0; border-bottom: 1px solid var(--mat-sys-outline-variant); }
  `,
})
export class StaffClaimDetail {
  protected readonly api = inject(ClaimsApi);
  private readonly snackBar = inject(MatSnackBar);

  readonly id = input.required<string>();
  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly panel = signal<Panel>(null);
  protected readonly text = signal('');
  protected readonly amount = signal(0);

  constructor() {
    effect(() => this.api.getClaim(this.id()).subscribe((c) => this.claim.set(c)));
  }

  can(action: string): boolean {
    return this.claim()?.allowedActions.includes(action) ?? false;
  }

  open(panel: Panel): void {
    this.panel.set(panel);
    this.text.set('');
  }

  openApprove(c: ClaimDetail): void {
    this.open('approve');
    this.amount.set(Math.min(Number(c.reserveAmount), Number(c.coverageLimit)));
  }

  openReserve(c: ClaimDetail): void {
    this.open('adjustReserve');
    this.amount.set(Number(c.reserveAmount));
  }

  /** Every action returns the updated claim, so the page refreshes from the source of truth. */
  run(request: Observable<ClaimDetail>, message: string): void {
    request.subscribe((c) => {
      this.claim.set(c);
      this.panel.set(null);
      this.snackBar.open(message, undefined, { duration: 2500 });
    });
  }
}
