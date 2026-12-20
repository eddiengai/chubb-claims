import { CurrencyPipe, DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ClaimsApi } from '../../core/api';

/** First notice of loss: the claimant reports an incident against one of their policies. */
@Component({
  selector: 'app-report-claim',
  imports: [ReactiveFormsModule, CurrencyPipe, DatePipe, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule],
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
                  {{ p.policyNumber }} · {{ p.type }} · {{ p.market }} (cover to {{ p.endDate | date: 'd MMM y' }})
                </mat-option>
              }
            </mat-select>
            @if (selectedPolicy(); as p) {
              <mat-hint>Coverage limit {{ p.coverageLimit | currency: p.currency : 'code' }}</mat-hint>
            }
          </mat-form-field>

          <mat-form-field>
            <mat-label>Date of incident</mat-label>
            <input matInput type="date" formControlName="incidentDate" [max]="today" />
          </mat-form-field>

          <mat-form-field>
            <mat-label>What happened?</mat-label>
            <textarea matInput rows="4" formControlName="description"></textarea>
            <mat-hint>At least 5 characters</mat-hint>
          </mat-form-field>

          <mat-form-field>
            <mat-label>Estimated loss amount</mat-label>
            <input matInput type="number" min="1" formControlName="claimedAmount" />
            @if (selectedPolicy(); as p) {
              <span matTextSuffix>{{ p.currency }}</span>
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

  protected readonly today = new Date().toISOString().slice(0, 10);
  protected readonly policies = toSignal(this.api.myPolicies(), { initialValue: [] });
  protected readonly submitting = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    policyId: ['', Validators.required],
    incidentDate: [this.today, Validators.required],
    description: ['', [Validators.required, Validators.minLength(5)]],
    claimedAmount: [0, [Validators.required, Validators.min(0.01)]],
  });

  private readonly policyId = toSignal(this.form.controls.policyId.valueChanges, { initialValue: '' });
  protected readonly selectedPolicy = computed(() => this.policies().find((p) => p.id === this.policyId()));

  submit(): void {
    if (this.form.invalid) return;
    this.submitting.set(true);
    this.api.submitClaim(this.form.getRawValue()).subscribe({
      next: (claim) => this.router.navigate(['/claimant/claims', claim.id]),
      error: () => this.submitting.set(false),
    });
  }
}
