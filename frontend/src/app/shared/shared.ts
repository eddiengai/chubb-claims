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

/** The claim's audit trail rendered as a timeline. */
@Component({
  selector: 'app-claim-timeline',
  imports: [DatePipe, MatIconModule, StatusBadge],
  template: `
    <ol class="timeline">
      @for (entry of claim().history; track $index) {
        <li>
          <mat-icon class="dot">radio_button_checked</mat-icon>
          <div>
            <div class="head">
              <app-status-badge [status]="entry.toStatus" />
              <span class="meta">{{ entry.changedAt | date: 'd MMM y, HH:mm' }} · {{ entry.changedBy }}</span>
            </div>
            @if (entry.note) {
              <div class="note">{{ entry.note }}</div>
            }
          </div>
        </li>
      }
    </ol>
  `,
  styles: `
    .timeline { list-style: none; padding: 0; margin: 0; }
    li { display: flex; gap: 8px; padding: 6px 0; }
    .dot { font-size: 18px; width: 18px; height: 18px; color: var(--mat-sys-primary); margin-top: 2px; }
    .head { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; }
    .meta { color: var(--mat-sys-on-surface-variant); font-size: 12px; }
    .note { margin-top: 2px; }
  `,
})
export class ClaimTimeline {
  readonly claim = input.required<ClaimDetail>();
}
