# Claims Platform (Take-Home Assessment)

A claims platform for motor and property claims across APAC markets. Claimants report incidents, track progress, answer questions and receive decisions. Claims officers pick up, assess and decide claims. Managers see team workload and outstanding liability per market.

- **Backend:** .NET 10. Two services connected by Kafka.
- **Frontend:** Angular 22. One app, with separate claimant and staff areas.
- **Infra:** Kafka (KRaft) and Kafka UI via Docker Compose, plus SQLite (one database per service).

Design decisions and their trade-offs: [docs/DECISIONS.md](docs/DECISIONS.md) · Domain terms: [docs/GLOSSARY.md](docs/GLOSSARY.md) · How AI was used: [AI_JOURNAL.md](AI_JOURNAL.md)

## Architecture

```
                         REST (user is waiting)                           
 ┌──────────────────┐   /api/v1/claims, /team ...   ┌──────────────────────────┐
 │ Angular web app  │ ─────────────────────────────▶ │ Claims.Api  :5252        │──▶ claims.db
 │ :4200            │                                │  • claim state machine   │    (claims, history,
 │  claimant area   │                                │  • mock auth, real authz │     info requests,
 │  staff area      │                                │  • transactional outbox  │     outbox)
 └──────────────────┘                                └────────────┬─────────────┘
          │  REST /api/v1/reporting/...                           │ outbox publisher (retry)
          │  (eventually consistent, polled)                      ▼
          │                                            Kafka topic "claim-events"
          │                                            (key = ClaimId → per-claim order)
          │                                                       │ consumer group "claims-reporting"
          ▼                                                       ▼
 ┌──────────────────────────────────────────────────────────────────────────┐
 │ Claims.Worker  :5262  • outstanding reserve by market • notifications     │──▶ claims-reporting.db
 │                       • idempotent (processed event ids) • manual commit  │    (read model)
 └──────────────────────────────────────────────────────────────────────────┘
```

**Why two services, and why Kafka?** Everything a user waits on is synchronous REST in Claims.Api. Side effects (reporting, notifications, and in future finance or fraud checks) consume events from Kafka. The API publishes once and doesn't know who is listening. A slow or failed consumer never blocks a claim decision, and a read model can be rebuilt by replaying the topic. The cost is that dashboards lag by a second or two. Full reasoning is in [DECISIONS.md](docs/DECISIONS.md).

## Run it locally

**Prerequisites:** Docker Desktop, .NET 10 SDK, Node 20+.

```powershell
# 1. Kafka + Kafka UI
docker compose up -d

# 2. Claims API (http://localhost:5252/swagger). Creates and seeds claims.db on first run.
cd backend/src/Claims.Api
dotnet run --launch-profile http

# 3. Claims Worker (http://localhost:5262), in a second terminal
cd backend/src/Claims.Worker
dotnet run --launch-profile http

# 4. Angular app (http://localhost:4200), in a third terminal
cd frontend
npm install
npm start
```

| URL | What |
|---|---|
| http://localhost:4200 | Web app. Pick a demo user on the "Sign in as…" screen |
| http://localhost:5252/swagger | API docs (Swagger UI). Click **Authorize** and paste a user id from `GET /api/v1/users` |
| http://localhost:5252/openapi/v1.json | The API contract (also committed as [docs/openapi.json](docs/openapi.json)) |
| http://localhost:8080 | Kafka UI. Browse the `claim-events` topic and see each message |
| http://localhost:5262/api/v1/reporting/outstanding-reserves | Worker read model |

**Tests:**
```powershell
cd backend
dotnet test
```
32 tests: claim state machine and rules, API flows and authorisation, worker projection, duplicates, ordering.

**Reset demo data:** stop the services, delete `backend/src/Claims.Api/claims.db` and `backend/src/Claims.Worker/claims-reporting.db`, run `docker compose down` then `docker compose up -d`, and start everything again.

### Demo users
| User | Role | Notes |
|---|---|---|
| Aisha Tan | Claimant (MY) | Motor and property policies, plus one expired policy (shows cover validation) |
| Daniel Lim | Claimant (SG) | |
| Priya Nair | Claimant (MY) | Has a claim waiting for her to answer a question |
| Wei Chen | Claimant (HK) | |
| Raj Kumar, Mei Ling Ong | Claims officers | |
| Sarah Wong | Claims manager | Dashboard and read-only claim access |

## Demo script (also a manual test plan)

1. **Claimant reports an incident.** Sign in as **Aisha** → Report incident → choose a policy, enter an amount → Submit. The claim page shows *Submitted*, and a notification appears within a few seconds (sent via Kafka).
2. **Cover validation.** Try Aisha's expired policy `MY-MOT-099870`. The API rejects it with a clear 400 message.
3. **Officer works the claim.** Sign in as **Raj** → Claims queue → *Unassigned* → open the claim → **Pick up** → **Request info**. Only the valid actions are offered; the API enforces the same rules.
4. **Claimant responds.** Sign in as **Aisha** → the claim shows "We need more information" → respond.
5. **Decision.** As **Raj**: **Approve** (amount capped at the coverage limit) → **Mark as settled**.
6. **Manager view.** Sign in as **Sarah** → Team dashboard. Outstanding liability per market (from the worker) and workload per officer (from the API).
7. **Kafka UI.** Open http://localhost:8080 → Topics → `claim-events` → Messages. Each event is keyed by ClaimId.
8. **Resilience: Kafka down.**
   ```powershell
   docker compose stop kafka
   ```
   Submit or decide a claim. The app still works, and Claims.Api logs `Outbox publish failed … events stay queued`. Then run:
   ```powershell
   docker compose start kafka
   ```
   Within seconds the outbox publishes, the worker processes, and the dashboard catches up.
9. **Resilience: worker down.** Stop Claims.Worker, make changes, start it again. It resumes from its committed offset and catches up.

## API overview

| Method | Path | Who |
|---|---|---|
| GET | `/api/v1/users`, `/api/v1/me` | public (demo) / any |
| GET | `/api/v1/policies/mine` | claimant |
| POST | `/api/v1/claims` | claimant: report incident |
| GET | `/api/v1/claims?status=&assignee=me\|unassigned\|all&openOnly=` | claimant (own) / staff (queue) |
| GET | `/api/v1/claims/{id}` | owner or staff. Includes `allowedActions` |
| POST | `/api/v1/claims/{id}/pickup` | officer |
| POST | `/api/v1/claims/{id}/info-requests` | assigned officer |
| POST | `/api/v1/claims/{id}/info-requests/{rid}/response` | claimant |
| POST | `/api/v1/claims/{id}/approve` · `/reject` · `/settle` | assigned officer |
| PATCH | `/api/v1/claims/{id}/reserve` | assigned officer |
| GET | `/api/v1/team/workload` | staff |
| GET | `/api/v1/reporting/outstanding-reserves` | worker (read model) |
| GET | `/api/v1/reporting/notifications` | worker, for the current user |

Errors are RFC 9457 ProblemDetails: 400 for a broken rule or bad input, 401 with no user, 403 when not allowed, 404 when not found (or not yours), 409 for an invalid status transition.

## Repository layout
```
backend/
  src/Claims.Api          REST API, domain (Domain/Claim.cs = state machine), EF Core, outbox
  src/Claims.Worker       Kafka consumer, reporting read model, reporting endpoints
  src/Claims.Contracts    ClaimEvent: the Kafka message contract shared by producer and consumer
  tests/                  xUnit: domain, API integration, worker processor
frontend/                 Angular app (core/ shared/ features/login|claimant|staff)
docs/                     DECISIONS.md, GLOSSARY.md, openapi.json
docker-compose.yml        Kafka + Kafka UI
AI_JOURNAL.md             how the AI was directed, challenged and overridden
```

## Known shortcuts (deliberate, given the time box)
- **Authentication is mocked** (`X-User-Id` header), but authorisation checks are real. The worker trusts the header for notifications.
- **SQLite** instead of a server database. Migrations run on startup.
- **One reserve per claim.** Real systems hold reserve lines per exposure and coverage.
- **No uploads, real email/SMS, payments or currency conversion.**
- **Kafka has no automated tests** (it was verified manually as above). There are no dead-letter topic, schema registry or frontend tests.
- **Polling** instead of push for dashboard updates.

See [DECISIONS.md](docs/DECISIONS.md#what-i-would-do-next) for what I'd do next.
