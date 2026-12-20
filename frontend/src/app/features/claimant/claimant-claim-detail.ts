import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { MarketPipe } from '../../shared/market';
import { Component, computed, effect, inject, input, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { ClaimsApi } from '../../core/api';
import { ClaimDetail } from '../../core/models';
import { ClaimTimeline, StatusBadge } from '../../shared/shared';

/** "Track my claim": status, timeline, decision, and answering the officer's questions. */
@Component({
  selector: 'app-claimant-claim-detail',
  imports: [MarketPipe, RouterLink, MoneyPipe, DatePipe, FormsModule, MatButtonModule, MatCardModule, MatFormFieldModule, MatIconModule, MatInputModule, StatusBadge, ClaimTimeline],
  template: `
    <a mat-button routerLink="/claimant"><mat-icon>arrow_back</mat-icon> My claims</a>

    @if (claim(); as c) {
      <div class="title">
        <h1>{{ c.claimNumber }}</h1>
        <app-status-badge [status]="c.status" />
      </div>

      @if (openRequest(); as request) {
        <mat-card class="attention">
          <mat-card-header><mat-card-title>We need more information</mat-card-title></mat-card-header>
          <mat-card-content>
            <p>{{ request.question }}</p>
            <mat-form-field class="full">
              <mat-label>Your response</mat-label>
              <textarea matInput rows="3" [(ngModel)]="response"></textarea>
            </mat-form-field>
            <button mat-flat-button [disabled]="!response().trim()" (click)="respond(c.id, request.id)">Send response</button>
          </mat-card-content>
        </mat-card>
      }

      <div class="grid">
        <mat-card>
          <mat-card-header><mat-card-title>Claim details</mat-card-title></mat-card-header>
          <mat-card-content>
            <dl>
              <dt>Policy</dt><dd>{{ c.policyNumber }} ({{ c.type }}, {{ c.market | market }})</dd>
              <dt>Incident date</dt><dd>{{ c.incidentDate | date: 'd MMM y' }}</dd>
              <dt>Description</dt><dd>{{ c.description }}</dd>
              <dt>Amount claimed</dt><dd>{{ c.claimedAmount | money: c.currency }}</dd>
              <dt>Handled by</dt><dd>{{ c.assignedOfficerName ?? 'Waiting for an officer' }}</dd>
              @if (c.approvedAmount !== null && c.approvedAmount !== undefined) {
                <dt>Approved amount</dt><dd>{{ c.approvedAmount | money: c.currency }}</dd>
              }
              @if (c.decisionReason) {
                <dt>Decision notes</dt><dd>{{ c.decisionReason }}</dd>
              }
            </dl>
          </mat-card-content>
        </mat-card>

        <mat-card>
          <mat-card-header><mat-card-title>Progress</mat-card-title></mat-card-header>
          <mat-card-content><app-claim-timeline [claim]="c" /></mat-card-content>
        </mat-card>
      </div>
    }
  `,
  styles: `
    .title { display: flex; align-items: center; gap: 12px; }
    .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; margin-top: 16px; }
    .attention { border-left: 4px solid #ad1457; }
    .full { width: 100%; }
    dl { display: grid; grid-template-columns: 140px 1fr; gap: 6px 12px; margin: 0; }
    dt { color: var(--mat-sys-on-surface-variant); }
    dd { margin: 0; }
  `,
})
export class ClaimantClaimDetail {
  private readonly api = inject(ClaimsApi);

  readonly id = input.required<string>(); // bound from the :id route parameter
  protected readonly claim = signal<ClaimDetail | null>(null);
  protected readonly response = signal('');
  protected readonly openRequest = computed(() => {
    const c = this.claim();
    return c?.allowedActions.includes('respond') ? c.infoRequests.find((r) => !r.response) ?? null : null;
  });

  constructor() {
    effect(() => this.api.getClaim(this.id()).subscribe((c) => this.claim.set(c)));
  }

  respond(claimId: string, requestId: string): void {
    this.api.provideInfo(claimId, requestId, this.response()).subscribe((c) => {
      this.claim.set(c);
      this.response.set('');
    });
  }
}
