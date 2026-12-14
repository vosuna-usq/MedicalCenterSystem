# ADR-0002: Partition data by `LocationId` in one shared database; enforce scoping in EF Core and in Postgres row-level security

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- We start with 3 locations. Each has its own specialists, schedules and administrators.
- **Patients are not tied to a location.** They can search and book at any location.
- An **administrator manages exactly one location** and must not read or change another location's data. The NFR is explicit: *"location scoping enforced in the data access, not only in controllers."*
- This is health data. A scoping bug is a privacy incident, not just a functional defect.

## Options considered

### Option A: one database per location
- ➕ Strongest isolation.
- ➖ "Search all locations" becomes a fan-out across databases. Patients and the shared catalogue would be duplicated.
- ➖ Migrations, backups and connection strings multiply with every new location.

### Option B: one schema per location
- ➕ Good isolation, one server.
- ➖ The same cross-location search problem. Dynamic schema selection complicates EF Core and its migrations.

### Option C: shared schema with a `LocationId` column (**chosen**)
- ➕ Searching across locations is a single indexed query. A new location is a new row, not a deployment.
- ➖ Isolation depends on every query being filtered, so we enforce the filter **twice** (below).

## Decision

**Option C, defended in depth:**

1. **Model.**
   - Every location-owned table (`doctors`, `slots`, `days_off`, `appointments`) has a non-null `location_id`. Location-owned entities implement `ILocationScoped`. Composite indexes start with `location_id`, for example `slots(location_id, starts_at_utc)`.
   - **Composite foreign keys keep `location_id` consistent:**
     - `slots`, `days_off` and doctor `users` reference `doctors(id, location_id)`, so a row can't point at a doctor from another location.
     - `appointments` reference `slots(id, location_id, doctor_id, starts_at_utc)`, so the copied columns always match the slot.
     - Without these keys, RLS alone would accept a row that is inside the caller's scope but references another location's doctor.
2. **Application/EF Core layer.** A scoped `ICurrentUser` resolves the caller from the JWT.
   - **Location filter:** a global query filter on every `ILocationScoped` entity applies `location_id = currentUser.LocationId` for administrators and doctors.
   - **Own-data filters:**
     - `users`: your own account, or an administrator's location.
     - `patients`: staff, or the patient's own record (BR-08).
   - **Writes:** a `SaveChanges` interceptor applies the same rules. An admin cannot insert or move a row into another location. Accounts and credentials can only be written by the system (the migrator).
3. **Database layer: Postgres row-level security**, as a safety net for any query that bypasses EF (raw SQL, a forgotten `IgnoreQueryFilters()`):
   - The API connects as a **non-owner role** (`app_user`), so RLS applies. Migrations run as the owner role.
   - On every connection open, an EF Core `DbConnectionInterceptor` sets `app.location_scope` (`<location-id>` | `all`), `app.role`, `app.user_id` and `app.patient_id`.
   - Policies:
     - Location-owned tables: `app_scope_is_all() OR location_id = app_scope_location()`, for both reads and writes.
     - `users`: system, own row, or same-location administrator; read-only for `app_user`.
     - `patients`: staff, or own row.
     - `user_credentials`: no grant and no policy, so it is unreadable (see [ADR-0005](0005-authentication-and-authorization.md)).
   - **It fails closed:** a missing, empty or malformed setting resolves to NULL, and no rows are visible.
   - Location scopes: administrator → own location; doctor → own location; patient → `all` (patients may search everywhere); background workers → `all`.
   - **Least privilege:** no `DELETE` on appointments, no DDL, and new tables get no grants until a migration adds them explicitly.

## Consequences

- **Positive:** a scoping bug now needs **two** independent mistakes, one in the application and one in the database, to leak data. Search across locations stays a single fast query.
- **Negative / accepted risk:**
  - RLS adds a predicate to every query. It is negligible with `location_id`-leading indexes, and the load test will confirm it.
  - Session settings and connection pooling: Npgsql resets session state when a connection returns to the pool (we must not enable `No Reset On Close`). The interceptor sets the settings on every open anyway.
  - **The session settings are trusted.** `app_user` can call `set_config` itself. RLS here guards against *application bugs* (a forgotten filter or a hand-written query), not against an attacker who can run arbitrary SQL. That threat is covered by parameterized queries only (no string-built SQL) and is recorded in the threat model.
  - A patient's location scope is `all`, so at the database level a patient session can read other patients' **appointment** rows. Slot search needs this, because it must see which slots are taken. "Only my own appointments" is therefore enforced by the application filter and authorization tests. This is recorded as an open item.
- **Follow-ups:** an integration test that runs raw SQL as an admin of location A and asserts zero rows from location B, which proves RLS works on its own.

## In business terms

Each clinic's administrator only ever sees and changes their own clinic. That is enforced twice, so one coding mistake cannot expose another clinic's patients. Patients can still book at any clinic from one search.
