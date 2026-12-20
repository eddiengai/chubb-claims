# AI working journal

Running log of how I worked with the AI (Claude Code, Claude Opus 5.5) on this assessment: what I asked, what I accepted, what I challenged and what I overrode.
Entries are drafted with the AI from our session as we go, then reviewed and edited by me.

**Legend:** ✅ accepted · ❓ challenged / questioned · ✋ overrode / changed · 📝 note

---

## 2026-12-20 — Session 1: brief, setup, design (before any code)

**Time:** design discussion until ~19:25 (start: _fill in_). Tool installation (Docker/WSL, Angular CLI, dotnet-ef) excluded.

### Understanding the brief
- 📝 Asked the AI to summarise the brief, deliverables, time limit and whether a recording is needed. Target 2–3h, hard cap 5h; no recording; the AI journal *is* the process record.
- ❓ The AI said "small commits". I checked: the brief says *meaningful* commit history, not small. The AI corrected itself: aim for commits that are logical steps, not noise.
- 📝 The recruiter email says submit by **20 Dec 2026** (today) as a public repo link. Re-planned around that.

### Decisions in one-by-one discussion
I insisted on going through each decision one at a time and treating anything I had not explicitly confirmed as pending. All decisions are in [docs/DECISIONS.md](docs/DECISIONS.md).

- ✅ **C#/.NET 10** backend: my strongest stack, and the panel will probe the backend hardest.
- ✅ **Two services (Claims.Api + Claims.Worker)** split on sync/async lines, over one service (Kafka would be decorative) or microservices (premature).
- ❓ **Is Kafka actually required?** The brief says "our platforms use both REST and Kafka, you decide what uses which". It's not literally mandatory, but it's clearly expected. Decision: include it, kept small.
- ❓ **"Why not just use REST, wouldn't it be faster?"** I pushed on this as the obvious panel question. Agreed answer: at demo size, a SQL `SUM` is simpler and instant. Kafka is justified by many consumers, failure isolation, a CQRS read model and replay at Chubb scale. Trade-off: eventual consistency on dashboards. I want to be honest about this in the walkthrough rather than oversell Kafka.
- ❓ **"What if Kafka is down?"** This exposed a gap. The AI's first sketch published to Kafka directly after saving to the DB (the dual-write problem: false error or lost event). ✋ Added the **transactional outbox** + **idempotent consumer** to the design. The REST API now keeps working with Kafka down, and events catch up later.
- ❓ **"What does 'reporting is down' mean?"** I clarified that it is the worker, not the API. Its consumer offset lets it catch up after a restart.
- ✅ **SQLite, one DB per service**, to minimise local setup risk tonight. EF Core makes Postgres a config swap.
- ❓ **"Is this the industry-standard data model? Check the net."** The AI checked Guidewire ClaimCenter docs and reserve definitions. Finding: in claims systems, **"Exposure" is a sub-part of a claim** with its own reserve line, not a total. ✋ Renamed the AI's proposed `MarketExposure` to **`OutstandingReserveByMarket`** and the DB from `exposure.db` to `claims-reporting.db`. Policy + Claim confirmed as the standard P&C backbone. Documented simplification: one reserve per claim.
- ✅ **Lifecycle:** Submitted → UnderReview ⇄ InfoRequested → Approved/Rejected → Settled, enforced in the backend (409 on invalid transitions).
- ✅ **Mock authentication, real authorisation**, so time goes to the domain rather than login screens.
- ❓ Asked whether this is a web or mobile app (web), and whether the Angular structure is industry standard. It is: standalone components, signals, lazy routes and guards are Angular's current recommendations. Caveat: Chubb's existing apps may still use NgModules/NgRx.
- ❓ **OpenAPI vs Swagger:** learned that OpenAPI is the spec (the contract file) and Swagger UI is a viewer for it. ✋ Chose Swagger UI over the AI's suggestion of Scalar because I know it.
- ❓ **"Can't we test Kafka?"** We can (Testcontainers), but it's skipped for time. Both sides of the Kafka boundary are unit-tested, and the full flow is checked manually, including a live "stop Kafka, keep working, restart, catch up" demo.

### Domain learning
- 📝 I'm new to insurance, so I asked for plain explanations of claims, policy, reserve and outstanding reserve. The AI will add a [GLOSSARY.md](docs/GLOSSARY.md).

### Scope and time
- ✋ Initially capped at 21:00, then decided to allow more time to improve quality, within the 5h hard cap and the midnight deadline.
- 📝 Frontend is prioritised from the bottom up: if the backend runs long, the UI shrinks, not backend quality (following the brief's guidance).

---

## Build log
