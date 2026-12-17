# ADR-0004: Call the insurer through a resilience pipeline; when it can't answer, hold the slot as *Pending eligibility* with an expiry

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead, with the clinic: "hold the slot" was agreed

## Context

- Before confirming a booking, we must check the patient's insurance eligibility with an external service.
- That service answers in **100 ms to 3 s**, fails **about 20%** of the time, and sometimes returns **429 Too Many Requests**.
- NFR: explicit timeouts and a resilience pipeline; **failures never leave a slot blocked forever**.
- Required tests: with the service down or timing out, bookings behave as designed and the slot is never left blocked; once the service recovers, pending bookings are resolved.

## Options considered

### Option A: strict synchronous check; fail the booking if the insurer doesn't answer
- ➕ Simplest. No booking is ever confirmed without a verified answer.
- ➖ About 1 in 5 booking attempts would fail, and during an insurer outage **nobody can book**. The patient loses the slot to someone else while retrying. Bad for patients and for clinic revenue.

### Option B: confirm immediately and check eligibility later
- ➕ Booking never waits on the insurer.
- ➖ Patients see "Confirmed" and may later be told they are not covered, which is a worse experience and creates support calls. The clinic may deliver uncovered consultations.

### Option C: hold the slot as `PendingEligibility` with an expiry and resolve it in the background (**chosen**)
- ➕ The patient **keeps the slot** while we wait for the insurer, and "Confirmed" always means verified.
- ➕ The insurer's bad moments don't turn into lost bookings.
- ➖ One more state, a background worker, and a short window where the patient sees "Pending".

### Option D: message broker / outbox with a dedicated eligibility consumer
- ➕ Most robust at scale.
- ➖ A broker to run and monitor. That is over-engineered for this volume; a database-backed worker gives the same behaviour. It is the upgrade path if volume grows.

## Decision

**Option C.**

**1. Resilience pipeline** on the typed `HttpClient` (`Microsoft.Extensions.Http.Resilience`, Polly v8). From outermost to innermost:

| Strategy | Setting | Why |
|---|---|---|
| Total request timeout | 4 s | The patient waits at most about 4 s before we fall back to Pending. |
| Retry | 2 retries, exponential backoff + jitter (≈200 ms base); retry on 5xx, 408, 429 and timeouts; **honours `Retry-After`** on 429 | Most of the ~20% failures are transient. Jitter avoids retry storms. |
| Circuit breaker | open at ≥50% failures over 30 s with ≥10 calls; 30 s break | During an outage we stop calling at once and go straight to Pending instead of making every patient wait 4 s. |
| Attempt timeout | 2 s | Cuts off the slowest calls so there is room to retry within the total. |

All values live in configuration, are reviewed against the load test, and are emitted as OpenTelemetry metrics and traces.

**2. Booking flow (`POST /appointments`):**

We **take the slot first and call the insurer after**:
- The appointment is inserted as `PendingEligibility`, with `hold_expires_at = now + 15 min` (configurable; never later than the slot start), in the concurrency-safe transaction of [ADR-0003](0003-booking-concurrency.md). The race is settled before we spend any time on the insurer.
- The insurer is then called **outside** the transaction, so a slow insurer never keeps a database transaction open.

| Insurer outcome within the budget | Final status | HTTP response | Slot |
|---|---|---|---|
| Eligible | `Confirmed` | `201 Created` | taken |
| Not eligible (a definitive answer) | `Rejected` | `422` ProblemDetails: "insurance not eligible" | released immediately |
| Timeout, error, 429 exhausted, or circuit open | stays `PendingEligibility` | `202 Accepted` + `Location` header | **held** until resolved or expired |

**3. Background resolution:** an `EligibilityReconciliationWorker` (`BackgroundService`) runs every 30 s.
- It claims pending appointments with `FOR UPDATE SKIP LOCKED`, so multiple API instances never process the same row twice.
- It re-checks each one through the same pipeline:
  - Eligible → `Confirmed`.
  - Not eligible → `Rejected`, which releases the slot.
  - Still failing → leave it pending.
- Hold expired → `Expired`, which releases the slot. **This guarantees no slot is blocked forever**, even if the insurer never comes back.
- Every transition is logged with the appointment ID and trace ID, so the clinic can answer "what happened to this appointment?" (a spec quality expectation).

**Implementation notes (2026-12-16):**
- **No row lock across the insurer call.** Each pass runs two short transactions, then calls the insurer outside any transaction:
  1. Lapsed holds are taken `FOR UPDATE SKIP LOCKED`, expired and committed.
  2. Live pending holds are claimed `FOR UPDATE SKIP LOCKED`, and `last_eligibility_attempt_at_utc` is stamped as a **lease**; the claim then commits. A hold is due only once its last attempt (or, before any, its booking) is older than one interval, so other instances skip claimed rows, and the worker never races a booking whose own insurer call is still running.
  3. The insurer calls run in parallel (bounded), and each transition is saved on its own. `xmin` makes a racing patient cancel, booking or day off win cleanly: the loser's change is discarded and logged.
- **System identity.** The worker's DI scopes are created by `SystemIdentity.CreateSystemScope()`, which marks the scope so `ICurrentUser` resolves to `SystemCurrentUser`. Request scopes always get the JWT caller: the marker can only be set in code, before the scope resolves anything, and never while an HTTP request is in flight.
- **Day off.** A day off locks the appointments it cancels (`FOR UPDATE`). A booking still waiting on the insurer then loses its save on `xmin` and answers with the clinic's cancellation, instead of the day off failing with a 409.
- **Rare outcomes at booking.** If the appointment ended up neither confirmed nor rejected (still pending, or cancelled meanwhile by a day off), booking answers `202` with `Location`; the client reads the final state there.
- **Simulator.** `src/Eligibility.Simulator` reproduces the brief's insurer (100 ms–3 s, about 20% `500`, about 5% `429` with `Retry-After`; a medical ID ending in `X` is not eligible). `PUT /faults` switches latency, rates and a "down" mode at run time, for demos and the load test.

**4. Appointment states:**
- `PendingEligibility → Confirmed | Rejected | Expired | Cancelled`
- `Confirmed → Cancelled | Completed`
- `HoldsSlot` = {`PendingEligibility`, `Confirmed`}

## Consequences

- **Positive:** an insurer outage reduces the experience ("Pending, we'll confirm shortly") but never stops booking. The behaviour can be tested against the simulator's fault modes.
- **Negative / accepted risk:**
  - **If the insurer is down longer than the hold window, the patient loses the slot** and has to rebook. We accepted this so that unverifiable bookings don't pile up.
  - A slot is unavailable to others for up to 15 minutes while it's pending.
  - Patients must poll or refresh to see the outcome; real notifications are out of scope.
- **Follow-ups:** the business-facing write-up (`docs/eligibility-decision.md`); a staff override to confirm a pending booking manually (backlog); a dashboard metric for the count and age of pending appointments.

## In business terms

When the insurer's system is slow or down, the patient's chosen time is **reserved, not lost**. We confirm automatically as soon as the insurer answers. If it hasn't answered within 15 minutes, the time is released so it doesn't sit empty, and the patient is asked to rebook.
