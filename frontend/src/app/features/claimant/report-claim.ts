import { DatePipe } from '@angular/common';
import { MoneyPipe } from '../../shared/money';
import { MarketPipe } from '../../shared/market';
import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ClaimsApi } from '../../core/api';

/** A money amount: digits, no leading zeros ("011"), at most 2 decimals. e.g. 1500 or 1500.50 */
const AMOUNT_PATTERN = /^(0|[1-9]\d*)(\.\d{1,2})?$/;

/** Formats a date as yyyy-MM-dd in local time (toISOString would shift it to UTC and could change the day). */
function toIsoDate(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

/** First notice of loss: the claimant reports an incident against one of their policies. */
@Component({
  selector: 'app-report-claim',
  imports: [MarketPipe, 
    ReactiveFormsModule, MoneyPipe, DatePipe,
    MatButtonModule, MatCardModule, MatDatepickerModule, MatFormFieldModule, MatInputModule, MatSelectModule,
  ],
  template: `
    <h1>Report an incident</h1>
    <mat-card class="card">
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field>
            <mat-label>Policy</mat-label>
            <mat-select formControlName="policyId">
              @for (p of policies(); track p.id) {
                <mat-option [value]="p.id">
                  {{ p.policyNumber }} · {{ p.type }} · {{ p.market | market }} (cover to {{ p.endDate | date: 'd MMM y' }})
                </mat-option>
              }
            </mat-select>
            @if (selectedPolicy(); as p) {
              <mat-hint>Coverage limit {{ p.coverageLimit | money: p.currency }}</mat-hint>
            }
          </mat-form-field>

          <mat-form-field>
            <mat-label>Date of incident</mat-label>
            <input matInput [matDatepicker]="picker" formControlName="incidentDate" [max]="today" />
            <mat-datepicker-toggle matIconSuffix [for]="picker" />
            <mat-datepicker #picker />
            @if (form.controls.incidentDate.hasError('matDatepickerMax')) {
              <mat-error>The incident date can't be in the future.</mat-error>
            } @else if (form.controls.incidentDate.hasError('matDatepickerParse')) {
              <mat-error>Enter a valid date.</mat-error>
            }
          </mat-form-field>

          <mat-form-field>
            <mat-label>What happened?</mat-label>
            <textarea matInput rows="4" formControlName="description"></textarea>
            <mat-hint>At least 5 characters</mat-hint>
          </mat-form-field>

          <mat-form-field>
            <mat-label>Estimated loss amount</mat-label>
            <input matInput inputmode="decimal" autocomplete="off" formControlName="claimedAmount" placeholder="e.g. 1500.00" />
            @if (selectedPolicy(); as p) {
              <span matTextSuffix>{{ p.currency }}</span>
            }
            @if (form.controls.claimedAmount.hasError('pattern')) {
              <mat-error>Enter an amount like 1500 or 1500.50 (no leading zeros, up to 2 decimals).</mat-error>
            } @else if (form.controls.claimedAmount.hasError('positive')) {
              <mat-error>The amount must be greater than zero.</mat-error>
            }
          </mat-form-field>

          <div class="actions">
            <button mat-flat-button type="submit" [disabled]="form.invalid || submitting()">Submit claim</button>
          </div>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .card { max-width: 640px; }
    form { display: flex; flex-direction: column; gap: 8px; }
    .actions { display: flex; justify-content: flex-end; }
  `,
})
export class ReportClaim {
  private readonly api = inject(ClaimsApi);
  private readonly router = inject(Router);

  protected readonly today = new Date();
  protected readonly policies = toSignal(this.api.myPolicies(), { initialValue: [] });
  protected readonly submitting = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    policyId: ['', Validators.required],
    incidentDate: [new Date(), Validators.required],
    description: ['', [Validators.required, Validators.minLength(5)]],
    claimedAmount: [
      '',
      [
        Validators.required,
        Validators.pattern(AMOUNT_PATTERN),
        (c: { value: string }) => (c.value && Number(c.value) <= 0 ? { positive: true } : null),
      ],
    ],
  });

  private readonly policyId = toSignal(this.form.controls.policyId.valueChanges, { initialValue: '' });
  protected readonly selectedPolicy = computed(() => this.policies().find((p) => p.id === this.policyId()));

  submit(): void {
    if (this.form.invalid) return;
    const value = this.form.getRawValue();
    this.submitting.set(true);
    this.api
      .submitClaim({
        policyId: value.policyId,
        incidentDate: toIsoDate(value.incidentDate),
        description: value.description,
        claimedAmount: Number(value.claimedAmount),
      })
      .subscribe({
        next: (claim) => this.router.navigate(['/claimant/claims', claim.id]),
        error: () => this.submitting.set(false),
      });
  }
}
