# ADR-0008: Record an append-only audit trail from EF Core, in the same transaction as each change

- **Status:** Accepted
- **Date:** 2026-12-17
- **Deciders:** Tech lead

## Context

- The clinic must be able to answer "who cancelled this appointment, and when?" (OI-28). Until now the only record was the log lines on stdout: no retention, no tamper protection, gone with the container.
- This is health data. An audit trail is expected to be **complete** (no change without its record), **attributable** (the real actor, not whoever an application bug claims) and **append-only**.
- The changes that matter are to doctors, days off and appointments. Patients, administrators, doctors and the eligibility worker (the system) all make them.
- Location scoping (ADR-0002) applies: the trail must not become a way to read another location's data.

## Options considered

### Option A: explicit audit calls in each use case
- ➕ Each entry can carry business wording ("cancelled by the clinic for a day off").
- ➖ Easy to forget in the next use case. Completeness rests on code review.

### Option B: database triggers on the audited tables
- ➕ Catches every write, raw SQL included.
- ➖ Business logic in PL/pgSQL that the team reviews less. Bulk raw-SQL writes (slot generation, blocking a day's slots) would produce thousands of rows.
- ➖ The trace ID, which links an entry to the logs, isn't available to the database.

### Option C: a `SaveChanges` interceptor (**chosen**)
- ➕ Every tracked change to an audited type is recorded automatically, in the same `SaveChanges` and so the same transaction. A change and its record commit or roll back together.
- ➕ The actor comes from `ICurrentUser`, the trace ID from the current `Activity`.
- ➖ Raw-SQL writes aren't seen. Today those are slot generation (idempotent bulk work) and the slots a day off blocks; the day off itself and every appointment it cancels are tracked and audited.

## Decision

**Option C, with the database guarding the trail:**

- **Table `audit_log`:** occurred at (UTC), location, actor user ID (null for the system), actor role, entity type and ID, action (`Created`, `Updated`, `Deleted`), the changes as JSON, and the trace ID.
- **What's recorded:**
  - Audited types: `Doctor`, `DayOff`, `Appointment`.
  - Created: all values. Updated: only the properties that changed, as `{"from": …, "to": …}`. Deleted: the last values.
  - Not recorded: the concurrency token, and the eligibility worker's lease stamps (attempt count and time), which change on every pass and mean nothing to the business. A change to those alone writes no row.
- **Ordering:** the audit interceptor runs after the location-scope interceptor, so only changes that passed the scoping checks are recorded.
- **Failed saves:** when a save throws (an `xmin` conflict that the worker or a booking recovers from), the context forgets the audit entries that save added. Otherwise the next save on the same context would record a change that never happened.
- **In the database:**
  - `app_user` may only `INSERT`: it can't read, update or delete the trail.
  - The insert policy pins each row to the session. The row must be inside the session's location scope, and its `actor_role` and `actor_user_id` must match the `app.role` and `app.user_id` the connection interceptor set. A bug can't record a change under someone else's name.
  - A trigger refuses `UPDATE`, `DELETE` and `TRUNCATE` for every role, the owner included. Removing it takes a deliberate DDL change, visible in a migration.

## Consequences

- **Positive:** "who did what, when" survives container restarts and lives with the data it describes. A change without its audit row is impossible for tracked writes.
- **Negative / accepted risk:**
  - Raw-SQL writes aren't audited. New ones must either be tracked writes or add their own entry; reviews must watch for this.
  - The trail grows without limit. Retention and archiving are a follow-up.
  - The owner role can still drop the trigger. That needs DDL rights the API doesn't have, and it shows up in a migration.
  - No screen reads the trail yet; reading it takes SQL as the owner (OI-29).
- **Follow-ups:**
  - An administrator view of an appointment's history, scoped to their location (OI-29).
  - Retained logs and traces through OpenTelemetry (OI-28), which complement the trail with the "why" around each change.

## In business terms

Every booking, cancellation, confirmation, schedule change and day off is now recorded with who did it and when, in the clinic's own database. Nobody, including the application itself, can alter or delete that record.
