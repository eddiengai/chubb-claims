# Glossary

Insurance terms used in this codebase, in plain language.

| Term | Meaning | Where in the code |
|---|---|---|
| **Policy** | The insurance contract: what is covered, up to what amount (coverage limit), and for which period. | `Policy` (seeded; stands in for a policy administration system) |
| **Premium** | What the customer pays for the policy. | Not modelled |
| **Claim** | A customer's request for the insurer to pay for a loss covered by their policy. | `Claim` aggregate |
| **Claimant** | The person making the claim. | `Claimant`, claimant area of the UI |
| **Claims officer / adjuster / handler** | Insurer staff who assess claims and decide them. | `Officer` (role ClaimsOfficer) |
| **FNOL (First Notice of Loss)** | The first report of an incident to the insurer. | `POST /api/v1/claims`, "Report incident" page |
| **Motor / Property** | Lines of business: vehicle damage vs. damage to a home or building. | `ClaimType` |
| **Market** | A country or region the insurer operates in, with its own currency and rules. | `Market` (MY, SG, HK, AU, TH, ID) |
| **Coverage limit** | The most the policy will pay. | `Policy.CoverageLimit`; approval and reserves are capped by it |
| **Case reserve** | The insurer's current estimate of what a specific claim will cost. Money "set aside" for it. Revised as more is learned. | `Claim.ReserveAmount`, `PATCH /claims/{id}/reserve` |
| **Outstanding reserve / outstanding liability** | The total of case reserves on claims that are still open: what the insurer may still have to pay. | `OutstandingReserveByMarket` in Claims.Worker |
| **Exposure** (in claims systems) | A sub-part of a claim tied to one coverage (e.g. vehicle damage vs. injury in the same accident), each with its own reserve line. *Not* the same as the aggregate above. | Not modelled (one reserve per claim) |
| **Settlement** | Paying the agreed amount and closing the claim. | `Settled` status |
| **Assessment** | Checking whether a loss is covered and what it is worth. | `UnderReview` status |
| **Exclusion** | Something the policy explicitly does not cover (e.g. wear and tear). | Free-text rejection reason |
| **Incurred** | Paid amounts plus outstanding reserves. A common actuarial figure. | Not modelled |
| **IBNR** | "Incurred but not reported": an actuarial estimate for claims that happened but haven't been reported yet. | Not modelled |

## Technical terms

| Term | Meaning here |
|---|---|
| **Producer / consumer** | Claims.Api produces events to Kafka; Claims.Worker consumes them. |
| **Topic / partition / key** | `claim-events` has 3 partitions. Messages are keyed by ClaimId, so one claim's events stay in order. |
| **Consumer group / offset** | `claims-reporting` remembers how far it has read. The offset is committed only after an event is saved. |
| **Transactional outbox** | The state change and its event are written in one DB transaction; a background publisher sends events to Kafka and retries if Kafka is down. |
| **Idempotent consumer** | Each event id is recorded, so a redelivered event is skipped rather than double-counted. |
| **Eventual consistency** | The reporting view catches up a moment after the source of truth changes. |
| **CQRS read model** | A separate, query-optimised copy of data (the worker's DB), built from events. |
| **ProblemDetails** | The standard JSON error format (RFC 9457) used for every API error. |
