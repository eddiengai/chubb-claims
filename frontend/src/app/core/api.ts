import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { backgroundContext } from '../shared/poll';
import {
  ClaimDetail,
  ClaimStatus,
  ClaimSummary,
  DemoUser,
  Notification,
  OutstandingReserves,
  Policy,
  SubmitClaimRequest,
  TeamWorkload,
} from './models';

/** Thin typed wrappers over the REST APIs. Routed via the dev proxy (proxy.conf.json). */
@Injectable({ providedIn: 'root' })
export class ClaimsApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1';

  demoUsers() {
    return this.http.get<DemoUser[]>(`${this.base}/users`);
  }

  myPolicies() {
    return this.http.get<Policy[]>(`${this.base}/policies/mine`);
  }

  listClaims(filter: { status?: ClaimStatus | null; assignee?: string | null; openOnly?: boolean } = {}, background = false) {
    let params = new HttpParams();
    if (filter.status) params = params.set('status', filter.status);
    if (filter.assignee) params = params.set('assignee', filter.assignee);
    if (filter.openOnly) params = params.set('openOnly', true);
    return this.http.get<ClaimSummary[]>(`${this.base}/claims`, { params, context: background ? backgroundContext() : undefined });
  }

  getClaim(id: string) {
    return this.http.get<ClaimDetail>(`${this.base}/claims/${id}`);
  }

  submitClaim(request: SubmitClaimRequest) {
    return this.http.post<ClaimDetail>(`${this.base}/claims`, request);
  }

  pickUp(id: string) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/pickup`, {});
  }

  requestInfo(id: string, question: string) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/info-requests`, { question });
  }

  provideInfo(id: string, requestId: string, response: string) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/info-requests/${requestId}/response`, { response });
  }

  approve(id: string, approvedAmount: number, note: string | null) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/approve`, { approvedAmount, note });
  }

  reject(id: string, reason: string) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/reject`, { reason });
  }

  settle(id: string) {
    return this.http.post<ClaimDetail>(`${this.base}/claims/${id}/settle`, {});
  }

  adjustReserve(id: string, reserveAmount: number, reason: string) {
    return this.http.patch<ClaimDetail>(`${this.base}/claims/${id}/reserve`, { reserveAmount, reason });
  }

  teamWorkload() {
    return this.http.get<TeamWorkload>(`${this.base}/team/workload`, { context: backgroundContext() });
  }
}

/** Claims.Worker's read-only reporting endpoints (eventually consistent, built from Kafka events). */
@Injectable({ providedIn: 'root' })
export class ReportingApi {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/v1/reporting';

  outstandingReserves() {
    return this.http.get<OutstandingReserves>(`${this.base}/outstanding-reserves`, { context: backgroundContext() });
  }

  notifications() {
    return this.http.get<Notification[]>(`${this.base}/notifications`, { context: backgroundContext() });
  }
}
