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

## Build log — 2026-12-20, ~19:25–19:55

The AI generated the code in steps, with one commit per step. I reviewed each step's summary and the running app. **⚠ = a decision the AI made during the build that was not in the agreed design: I need to review it and be ready to defend it.**

### Setup
- 📝 Git identity was my work email. The AI flagged that this would appear in a public repo sent to another company, and asked before committing. ✋ I chose my personal email for this repo only.
- 📝 NuGet: the latest EF Core (11.x) targets .NET 11, so it's pinned to EF Core 10.0.16 to match the .NET 10 SDK. A transitive `Microsoft.OpenApi 2.0.0` had a high-severity advisory; it's pinned to 2.13.1.
- ⚠ Kafka 4.0 in KRaft mode (no ZooKeeper) plus **kafbat/kafka-ui** (the maintained fork of provectus kafka-ui) in docker-compose.
  - **My review:** I asked what KRaft was and what problem it solves. Kafka used to need a separate ZooKeeper cluster for its metadata; Kafka 4.0 removed that, so KRaft is just the current standard. ✅ Accepted.

### Claims.Api
- ✅ State machine as a transition table inside the `Claim` aggregate. Controllers stay thin; every rule is unit-testable.
- ⚠ **Outbox written automatically in `SaveChangesAsync`**: the aggregate raises events, and the DbContext turns them into outbox rows in the same transaction. Nobody can "forget" to publish. Sync `SaveChanges()` throws, to force the async path.
  - **My review:** compared with adding outbox rows by hand in each action, this means a future action can't forget to publish. The trade-off is that it's less visible in the controllers, which a comment and DECISIONS.md cover. ✅ Accepted.
- ⚠ **Initial reserve = claimed amount, capped at the coverage limit.** On approval, the reserve becomes the approved amount.
  - **My review:** I asked how the reserve differs from the policy's coverage limit. The limit is a fixed ceiling from the policy; the reserve is the insurer's moving estimate of what it will really pay, within that ceiling. The AI was upfront that real insurers often start with an average reserve by claim type rather than trusting the claimed amount. I kept "claimed, capped at the limit" because it's simple and the officer adjusts it, and production would use type-based reserves agreed with the claims and actuarial teams. ✅ Accepted.
- ⚠ **`allowedActions` on the claim DTO**: the UI shows only valid buttons, and the API still enforces the rules. Claimants get 404 (not 403) for other people's claims, so ids can't be probed.
  - **My review:** the rules live in one place (the state machine), so the UI and the API can't disagree, and the UI is only a convenience. The API still returns 409/403 to anyone who bypasses it. 404 instead of 403 doesn't reveal that someone else's claim exists. ✅ Accepted.
- ⚠ Only two status-related event types (`ClaimSubmitted`, `ClaimStatusChanged`) plus `ReserveAdjusted`. "Info requested" is a status change, not a separate event.
  - **My review:** events carry the full claim state, so one generic status event covers every transition, and a new status won't need a new event type. The trade-off is that consumers filter by status instead of subscribing to, say, `ClaimApproved`. A specific event could be added later without breaking anything. ✅ Accepted.
- 🐞 **Bugs found by the smoke test, fixed before committing:**
  - Validation attributes on record properties made MVC throw (500). Moved them onto the constructor parameters.
  - EF treated new history rows (with app-generated Guid ids) as existing rows and issued UPDATEs, causing a concurrency exception. Fixed by marking child ids `ValueGeneratedNever`.
  - "Settle a submitted claim" returned 403 instead of 409 because the assignment check ran first. Reordered so state errors (409) come before permission errors.
- ✅ Verified with curl: full lifecycle, 409/403/400 cases, expired-policy validation, 21 events published.

### Claims.Worker
- ⚠ The worker keeps a **TrackedClaim** table and **recomputes** each market's total, instead of adding and subtracting deltas. It's more robust to missed or replayed events. Events carry the full claim state, so the worker never calls the API.
  - **My review:** a running +/− total goes wrong for good if Kafka redelivers an event (at-least-once delivery) or one is skipped. Overwriting each claim's row and re-summing gives the same answer on a duplicate and corrects itself on the next event, with event-ID dedup as a second guard. The trade-off is a sum query per event, which is fine at this scale. ✅ Accepted.
- ⚠ Out-of-order guard: an event older than the last one seen for a claim does not overwrite state.
  - **My review:** keying by ClaimId already keeps a claim's events in order, so this is a safety net that stops a late "Approved" event from reopening a settled claim. Caveat I'd raise: it compares timestamps from one API server's clock. With several API instances, a per-claim version number would be the safer comparison. ✅ Accepted.
- ⚠ Manual offset commit after the DB save. Poison messages are logged and skipped (a DLQ is in the "next" list).
  - **My review:** auto-commit can move the bookmark before the DB save, so a crash would lose the event. Committing after the save means at-least-once delivery, and duplicates are harmless because the consumer is idempotent. Skipping unreadable messages keeps one bad message from blocking everything behind it. The known gap is that skipped messages only exist in the logs; production would use a dead-letter topic. ✅ Accepted.
- ⚠ The worker DB uses `EnsureCreated`, not migrations, because it is a rebuildable projection.
  - **My review:** I asked what migrations actually are: versioned scripts that change table structure while keeping existing data. The API needs them because its DB is the source of truth. The worker's DB is a copy built from events, so "delete and replay" is acceptable. The catch is that a replay only works while Kafka still has every event (7-day default retention). ✅ Accepted for the demo, and ✋ I asked for the gap to be written down: it's now item 2 in DECISIONS.md "What I would do next" (worker migrations, plus indefinite retention or a snapshot re-publish).
- 📝 SQLite can't `SUM` decimals, so sums are done in memory. That's fine at this scale and noted as a Postgres item.

### Tests
- ✅ 32 tests, all passing: 18 domain, 5 API integration (no Kafka; we assert on outbox rows), and 9 worker processor tests (duplicates, ordering, per-currency totals, notification routing).

### End-to-end Kafka check (manual)
- ✅ With `docker compose stop kafka`, a claim submitted through the API still returned **201**. The outbox logged "publish failed… events stay queued" and backed off. After `docker compose start kafka`, the event was published and the worker updated Malaysia's reserve from 2,400 to 17,400 MYR.
- 🐞 Starting the API and the worker at the same time caused a file-lock build error. The services now start one after another (`--no-build` after one build).

### Frontend
- 🐞 The generated TypeScript types showed enums as numbers. .NET's OpenAPI generator reads the minimal-API JSON options, not the MVC ones. ✅ Fixed in the API, so the contract now says string enums and strictly numeric amounts.
- 🐞 SQLite drops `DateTime.Kind`, so timestamps were sent without 'Z' and would display in the wrong time zone. ✅ Added a UTC value converter in both DbContexts.
- ⚠ The dev proxy (`proxy.conf.json`) routes `/api/v1/reporting` to the worker and `/api` to the API, so no CORS is needed locally.
  - **My review:** I asked how Kafka fits in. The browser never talks to Kafka: it reads everything over REST (API, plus the worker for reporting), and Kafka is only between backend services. CORS is a browser-only rule, so it doesn't apply to API → Kafka → worker. That connection would be secured in production with a private network, TLS, SASL and per-service ACLs (locally it's open). In production an API gateway would do the proxy's path routing. ✅ Accepted.
- ✅ Clicked through in the browser: officer pick-up → approve; dashboard totals updated via Kafka; the claimant saw notifications.

---

## 2026-12-20 — Session 2: my own testing and review (~20:05 onwards)

I ran through the README demo script myself before pushing.

- ✋ **Error messages appeared at the bottom of the screen**, far from where I was looking. I asked for them at the top. The AI first placed them over the toolbar, which hid the navigation, so it moved them just below the toolbar. Applied to every message in the app.
- ✋ **The amount field accepted leading zeros** (`011`). I asked for this to be blocked. It's now validated as a money amount (no leading zeros, at most 2 decimals) with a clear error message.
- ✋ **Remove the up/down arrows** on amount fields: they're pointless for money. Removed everywhere, including the officer's approve and reserve fields.
- ✋ **Date of incident needed a date picker.** Added a Material datepicker with future dates blocked. 📝 The AI pointed out that converting the date with `toISOString()` would shift it to UTC and could change the day in Malaysia (UTC+8), so the date is formatted in local time.
- 📝 Side effect: the date picker pushed the initial bundle just over Angular's 500 kB warning budget, so the warning threshold was raised to 750 kB.
- ✋ **Amounts showed as `MYR11,111.00`** with no space. I asked for a space. Angular's currency pipe can't add one, so the AI made a small shared `money` pipe (`MYR 11,111.00`) and used it on every screen for consistency.
- ✋ **The "Adjust reserve" icon was a piggy bank** (`savings`). I asked for a proper icon; it's now `price_change`.
- ✋ **Timeline bullets looked like radio buttons**, which suggests they're clickable. I asked for a flow or checklist style. It's now a vertical flow: completed steps have a filled green tick, a connecting line, and the claim's current step is highlighted with a "Current step" label. Closed claims end with a tick (settled) or a cross (rejected). 📝 The filled icons first rendered as outlines because the icon font was loaded without its fill axis; this was fixed in `index.html`.
- ✋ **The sign-in page looked plain.** I asked for simple colour to look more professional. It now has a blue header band, a role-coloured initials avatar for each user (claimants blue, officers teal, manager purple) and a hover highlight.
- ❓ **I asked what the browser tab icon was.** It was Angular's default logo. It's replaced with a simple shield-and-tick SVG. 📝 The AI suggested not using Chubb's logo or colours: a generic look is safer for a candidate's demo than borrowing the company's branding. I agreed.
- ✅ The AI noticed markets displayed as "HongKong" and asked whether to fix it. I said yes. The API keeps the enum code `HongKong` (it's part of the contract and the Kafka events), and the display name "Hong Kong" is applied only in presentation: a `market` pipe in Angular and `Markets.DisplayName` for the sign-in label.
- ❓ **I asked whether the claims queue filter bar could be improved.** The AI pointed out three issues: mismatched heights between the toggle and the select, a tick that shifted the button width, and no result count. ✅ I accepted its proposal: an aligned 40px filter bar, an outlined "All statuses" select, no tick, and an "N claims" count.
- 🧪 **Kafka outage test (demo step 9), done by me.** I stopped `claims-kafka` in Docker Desktop and submitted a claim as Priya. It was accepted (201). The dashboard's workload counts updated straight away (REST), but the Malaysia reserve stayed at MYR 18,400 and the API log showed "Outbox publish failed… events stay queued". When I started Kafka again, the event was published and processed, and the dashboard moved to MYR 19,288 / 4 open claims without a refresh. ✅ Pass.
- ✋ **Found during that test:** Priya's notification only appeared after I refreshed her page, because My claims loaded notifications once. The AI had also flagged that the dashboard's polling would stop for good after one failed request. I asked for both fixes. Now a shared `poll()` helper refreshes every 10s, skips a failed round instead of stopping, and marks those requests as background so a downed worker doesn't pop an error every 10 seconds. My claims now refreshes both the claim statuses and the notifications. 📝 Verified by stopping the worker for 20s (no error pop-ups, last data kept), then having an officer pick up Priya's claim: her notification and status changed on screen without a refresh.

### Things I should be able to explain in the walkthrough
- Why the outbox and not "save then publish" (the dual-write problem).
- Why the consumer is idempotent (at-least-once delivery) and how per-claim ordering works (key = ClaimId).
- Why a direct SQL `SUM` would be simpler at this size, and why I still chose events (many consumers, isolation, replay).
- What is mocked (authentication, notifications) vs. real (authorisation, state rules, reserves).
