# ADR-0003: Enforce "one active appointment per slot" in the database with a partial unique index

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- BR-03: a slot holds at most one confirmed appointment. When two patients book the same slot at the same moment, exactly one wins and the other gets a clear message (`409 Conflict`).
- BR-04: a cancelled appointment releases its slot **at once**.
- BR-05: a day off makes the slots unbookable and cancels existing appointments. That can race with a booking in progress.
- [ADR-0004](0004-eligibility-integration-resilience.md) adds a `PendingEligibility` state that **also holds the slot**.
- The API may run as several instances, so an in-memory lock is not enough.

## Options considered

### Option A: application lock (`SemaphoreSlim`, in-process)
- ➖ Broken as soon as there are two API instances. Rejected.

### Option B: pessimistic lock on the slot row (`SELECT … FOR UPDATE`)
- ➕ Simple to reason about.
- ➖ Correctness depends on every code path remembering to take the lock, and contending requests wait in line.

### Option C: optimistic concurrency token on the slot (`xmin` / row version + `IsBooked` flag)
- ➕ No blocking; EF Core supports it natively.
- ➖ The invariant lives in a denormalized flag that must be kept in sync with appointment states on cancel, expire, reject and day off.

### Option D: partial unique index on appointments (**chosen**)
`CREATE UNIQUE INDEX ux_appointments_active_slot ON appointments(slot_id) WHERE status IN ('PendingEligibility','Confirmed');`
- ➕ The **database** guarantees the invariant, whatever code path or instance writes the row.
- ➕ BR-04 comes for free: changing status to `Cancelled` takes the row out of the index, and the slot is free in the same commit.
- ➕ The same index makes the "is this slot free?" check in search an indexed anti-join.
- ➖ The conflict shows up as a unique-violation exception (`23505`), which we must translate to `409`.

## Decision

**Option D**, plus one guard for the day-off race:

1. **Booking transaction:**
   - `SELECT … FROM slots WHERE id = @id AND is_bookable FOR SHARE`. A share lock does not block other bookings, but it does block a concurrent day-off update.
   - Insert the appointment.
   - Commit.
2. **Two simultaneous bookings:** both get the share lock, both insert, and the unique index lets exactly one commit. The loser's `23505` on `ux_appointments_active_slot` maps to `409 Conflict` with a ProblemDetails body: *"This slot is no longer available."*
3. **Day off:**
   - `UPDATE slots SET is_bookable = false …` takes row locks, so it waits for in-flight bookings on those slots.
   - Then `UPDATE appointments SET status = 'Cancelled', cancelled_by = 'Clinic' …`. Under read committed, that statement sees any booking that just committed, so nothing slips through.
   - Each cancelled appointment gets an audit and notification record. Real delivery is out of scope.
4. **Day off and schedule change vs. slot generation** (added with slot generation, 2026-12-16): the day off reads the slots to block, a schedule change checks there are no future slots, and generation reads the days off and the doctors' shifts, so each could miss the other's uncommitted rows. All of them lock the doctor row first: generation reads the active doctors with `FOR SHARE` (generations run side by side, and Postgres returns the committed version of a row it waited for), while a day off or a schedule change takes `FOR NO KEY UPDATE` (it waits for generations and they wait for it). Generation then inserts with `is_bookable = NOT EXISTS (day off on that local date)` in a new statement, which sees any day off committed while it waited.

## Consequences

- **Positive:** correctness doesn't depend on discipline. The required test, *exactly one of two simultaneous bookings succeeds against a real database*, exercises the real mechanism through Testcontainers.
- **Negative / accepted risk:** we rely on Postgres partial indexes (not portable to every database), which is acceptable given [ADR-0006](0006-persistence-and-data-access.md). The status list in the index predicate must change if new "holding" states are added; a unit test asserts the domain's `HoldsSlot` states match the index.
- **Follow-ups:** an idempotency key on `POST /appointments` so that a client retrying after a timeout doesn't get a confusing 409 (backlog).

## In business terms

Two patients can never be given the same appointment. The one who is a fraction of a second late sees immediately that the slot was taken and can pick another, and a cancelled slot is bookable again right away.
