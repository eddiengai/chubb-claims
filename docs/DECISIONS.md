# Architecture decisions

Decisions made before any code was written, in a design session with the AI. Each was discussed and explicitly approved; the reasoning and the challenges raised are in [AI_JOURNAL.md](../AI_JOURNAL.md).

## D1. Two backend services, split on sync/async lines
- **Claims.Api**: REST API that owns claims, policies, claimants, officers. Everything a user waits on.
- **Claims.Worker**: background service that consumes claim events from Kafka and builds reporting (outstanding reserves per market) and notifications.
- **Why not one service?** Producing and consuming Kafka in the same process would make Kafka decorative.
- **Why not microservices per entity?** Premature for this scope; more deployables than domain boundaries.

## D2. REST vs Kafka
| REST (user is waiting) | Kafka (side effects) |
|---|---|
| Report incident, view claims, pick up, request info / respond, approve / reject / settle, adjust reserve, read dashboards | `ClaimSubmitted`, `ClaimStatusChanged`, `InfoRequested`, `ReserveAdjusted` → reserve reporting, notifications |

Rule: if a person is staring at the screen waiting for the answer, it is REST. If it is a consequence of the action, it is an event.

**"Why not just call the reporting service over REST?"** For a demo-sized dataset, a direct SQL `SUM` would be simpler and instantly consistent. At Chubb scale, one claim event matters to many consumers (reporting, notifications, finance, fraud, data warehouse). Kafka lets the Claims API publish once without knowing its consumers, isolates failures, keeps heavy reads off the transactional DB (CQRS read model), and allows replay. The price is eventual consistency on dashboards, which is acceptable for reserve reporting.

## D3. Persistence: SQLite, one database per service
- `claims.db` (Claims.Api) and `claims-reporting.db` (Claims.Worker). The worker never reads the API's tables; it only knows what events tell it.
- SQLite = zero setup for a local demo. EF Core abstracts the provider; Postgres/SQL Server is a package + connection string change.

## D4. Domain model
- **Claims.Api:** Claimant, Officer, Policy, Claim, ClaimStatusHistory, InfoRequest, OutboxMessage.
- **Claims.Worker:** OutstandingReserveByMarket, Notification, ProcessedEvent.
- `ClaimedAmount` (what the claimant asks for) vs `ReserveAmount` (insurer's case-reserve estimate, set by the officer). Outstanding liability = sum of case reserves on open claims.
- **Naming:** "Exposure" was avoided for the aggregate because in claims systems (e.g. Guidewire ClaimCenter) an *exposure* is a sub-part of a claim tied to a coverage, with its own reserve line. The aggregate is the **outstanding reserve**.
- **Simplification:** one reserve per claim. Real systems model Claim → Exposure → ReserveLine per coverage.
- **Policy** is seeded and stands in for a separate policy administration system.

## D5. Claim lifecycle (state machine, enforced in the domain)
```
Submitted ─pickup→ UnderReview ─approve→ Approved ─settle→ Settled
                     │   ▲   └─reject→ Rejected
          request info│   │claimant responds
                     ▼   │
                 InfoRequested
```
- Invalid transitions → `409 Conflict` (ProblemDetails). Approval capped at the policy coverage limit.
- Every transition writes `ClaimStatusHistory` (audit trail) and an outbox event.
- Simplified: "Assigned" merged into UnderReview; no reopen, partial settlement, or authority limits.

## D6. Auth: mocked authentication, real authorisation
- "Sign in as…" picker of seeded users; the frontend sends `X-User-Id`. The API resolves the user and role (Claimant / Officer / Manager).
- Role and ownership checks are real: claimants see only their own claims, only the assigned officer can act on a claim.
- Production: replace the header with an Entra ID / JWT bearer token; the checks read the same user context.

## D7. Frontend: one Angular app, role-based lazy feature areas
- `core/` (current user, interceptor, guards), `shared/`, `features/login|claimant|staff`.
- Standalone components + signals, Angular Material, plain services (no NgRx at this size).
- Guards are UX only; the API is the gatekeeper.

## D8. Contract: code-first OpenAPI
- .NET 10's built-in OpenAPI generates `openapi.json` from controllers/DTOs; Swagger UI displays it. A copy is committed under `docs/`.
- DTOs are separate from entities. Errors use ProblemDetails (RFC 9457). Routes are versioned `/api/v1`.
- With separate frontend/backend teams, contract-first would be preferred.

## D9. Async in the UI
- Claim status is read from the source of truth synchronously, so it is always current after an action.
- Reporting is eventually consistent: dashboards poll every ~10s and show "last updated".
- Next step: push via SSE/SignalR.

## D10. Reliable events: transactional outbox + idempotent consumer
- **Problem (dual write):** saving to the DB and publishing to Kafka cannot be made atomic. If Kafka is down, either the user sees a false error or the event is silently lost.
- **Outbox:** the state change and the event are written in one DB transaction; a background publisher in Claims.Api sends pending messages to Kafka and retries until it succeeds. Kafka being down never breaks the REST API.
- **Idempotent consumer:** outbox gives at-least-once delivery, so the worker records processed event IDs and skips duplicates.
- Events are keyed by `ClaimId`, so each claim's events stay ordered within a partition.

## D11. Testing by business risk
- xUnit unit tests: claim state machine and rules; worker reserve projection and duplicate handling.
- Integration tests (`WebApplicationFactory`, throwaway SQLite): main flows and authorisation.
- Kafka is verified manually (see README demo script, including a "Kafka down" scenario). Next step: Testcontainers.

## Out of scope (deliberately)
Real authentication, document uploads, real email/SMS, payments, per-coverage exposures/reserve lines, multi-currency conversion and per-market rules, reopening claims, real-time push, frontend tests, CI/CD and cloud deployment.
