import { DatePipe } from '@angular/common';
import { Component, computed, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { ClaimDetail, ClaimStatus } from '../core/models';

const STATUS_LABELS: Record<ClaimStatus, string> = {
  Submitted: 'Submitted',
  UnderReview: 'Under review',
  InfoRequested: 'Info requested',
  Approved: 'Approved',
  Rejected: 'Rejected',
  Settled: 'Settled',
};

export function statusLabel(status: ClaimStatus | null | undefined): string {
  return status ? STATUS_LABELS[status] : '';
}

/** Coloured pill for a claim status. Used by both the claimant and staff areas. */
@Component({
  selector: 'app-status-badge',
  template: `<span class="badge" [class]="'badge status-' + status()">{{ label() }}</span>`,
  styles: `
    .badge { display: inline-block; padding: 2px 10px; border-radius: 12px; font-size: 12px; font-weight: 500; white-space: nowrap; }
    .status-Submitted { background: #e3f2fd; color: #0d47a1; }
    .status-UnderReview { background: #fff3e0; color: #e65100; }
    .status-InfoRequested { background: #fce4ec; color: #ad1457; }
    .status-Approved { background: #e8f5e9; color: #1b5e20; }
    .status-Rejected { background: #eceff1; color: #455a64; }
    .status-Settled { background: #ede7f6; color: #4527a0; }
  `,
})
export class StatusBadge {
  readonly status = input.required<ClaimStatus>();
  protected readonly label = computed(() => statusLabel(this.status()));
}

/**
 * The claim's audit trail as a vertical flow: completed steps get a tick, connected by a line,
 * and the claim's current step is highlighted (or shown as closed once settled or rejected).
 */
@Component({
  selector: 'app-claim-timeline',
  imports: [DatePipe, MatIconModule, StatusBadge],
  template: `
    <ol class="flow">
      @for (entry of claim().history; track $index; let last = $last) {
        <li [class]="stepClass(last, entry.toStatus)">
          <mat-icon class="marker">{{ stepIcon(last, entry.toStatus) }}</mat-icon>
          <div class="content">
            <div class="head">
              <app-status-badge [status]="entry.toStatus" />
              @if (last && isOpen()) {
                <span class="current-label">Current step</span>
              }
            </div>
            @if (entry.note) {
              <div class="note">{{ entry.note }}</div>
            }
            <div class="meta">{{ entry.changedAt | date: 'd MMM y, HH:mm' }} · {{ entry.changedBy }}</div>
          </div>
        </li>
      }
    </ol>
  `,
  styles: `
    .flow { list-style: none; padding: 0; margin: 0; }
    li { position: relative; display: grid; grid-template-columns: 24px 1fr; gap: 12px; padding-bottom: 18px; }
    li:last-child { padding-bottom: 0; }
    /* connector line from this step's marker down to the next one */
    li:not(:last-child)::before {
      content: ''; position: absolute; left: 11px; top: 26px; bottom: 0; width: 2px;
      background: var(--mat-sys-outline-variant);
    }
    .marker { font-size: 24px; width: 24px; height: 24px; font-variation-settings: 'FILL' 1; }
    .done .marker { color: #2e7d32; }
    .current .marker { color: var(--mat-sys-primary); }
    .closed-rejected .marker { color: #607d8b; }
    .head { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; min-height: 24px; }
    .current-label { font-size: 12px; font-weight: 500; color: var(--mat-sys-primary); }
    .note { margin-top: 4px; }
    .meta { margin-top: 2px; color: var(--mat-sys-on-surface-variant); font-size: 12px; }
  `,
})
export class ClaimTimeline {
  readonly claim = input.required<ClaimDetail>();
  protected readonly isOpen = computed(() => !['Settled', 'Rejected'].includes(this.claim().status));

  protected stepIcon(last: boolean, status: ClaimStatus): string {
    if (!last) return 'check_circle';
    if (this.isOpen()) return 'pending';
    return status === 'Rejected' ? 'cancel' : 'check_circle';
  }

  protected stepClass(last: boolean, status: ClaimStatus): string {
    if (!last) return 'done';
    if (this.isOpen()) return 'current';
    return status === 'Rejected' ? 'closed-rejected' : 'done';
  }
}
