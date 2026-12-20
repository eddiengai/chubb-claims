// Friendly aliases over the types generated from the backend's OpenAPI contract
// (src/app/core/api.generated.ts, regenerate with `npm run api:types`). Never edit the generated file by hand.
import { components } from './api.generated';

type Schemas = components['schemas'];

export type UserRole = Schemas['UserRole'];
export type ClaimStatus = Schemas['ClaimStatus'];
export type DemoUser = Schemas['DemoUserDto'];
export type Policy = Schemas['PolicyDto'];
export type ClaimSummary = Schemas['ClaimSummaryDto'];
export type ClaimDetail = Schemas['ClaimDetailDto'];
export type SubmitClaimRequest = Schemas['SubmitClaimRequest'];
export type TeamWorkload = Schemas['TeamWorkloadDto'];

// Claims.Worker endpoints are minimal APIs without a published contract, so they are typed by hand.
export interface MarketReserve {
  market: string;
  currency: string;
  openClaimCount: number;
  totalOutstandingReserve: number;
  updatedAt: string;
}

export interface OutstandingReserves {
  asOf: string;
  lastEventProcessedAt: string | null;
  markets: MarketReserve[];
}

export interface Notification {
  id: string;
  claimId: string;
  claimNumber: string;
  message: string;
  createdAt: string;
}
