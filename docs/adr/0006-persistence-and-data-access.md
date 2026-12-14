# ADR-0006: Use PostgreSQL with EF Core and specific (not generic) repositories; run migrations from a one-shot container

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- We need durable storage for doctors, patients, schedules, appointments and the audit trail.
- The database needs:
  - concurrency guarantees ([ADR-0003](0003-booking-concurrency.md)),
  - row-level security ([ADR-0002](0002-location-partitioning-and-scoping.md)),
  - slot search **under 300 ms at p95 with 50 concurrent users**,
  - **safe migrations**.
- Everything runs in `docker compose`, with no cloud deployment.

## Options considered

### Database
| Option | ➕ | ➖ |
|---|---|---|
| **PostgreSQL** (chosen) | Partial unique indexes, row-level security, `FOR UPDATE SKIP LOCKED`, free, a light official image, first-class Npgsql/EF Core provider, works with Testcontainers | Less familiar to some .NET teams than SQL Server |
| SQL Server | Familiar to .NET teams | Its row-level security is clumsier; the container image is heavy (~1.5 GB) and has licensing considerations |

### Data-access pattern
| Option | ➕ | ➖ |
|---|---|---|
| Generic `IRepository<T>` over EF Core | Looks uniform | Re-wraps what `DbContext` already is (a unit of work plus repositories), hides `IQueryable` power, and grows leaky `GetAll(Expression…)` methods. A well-known anti-pattern. |
| `DbContext` used directly in use cases | Least code | Application layer depends on EF Core; harder to unit-test business rules |
| **Specific repositories** (chosen) | Intent-revealing methods (`TryBookAsync`, `SearchAvailableSlotsAsync`, `ClaimPendingAsync`), no EF types in Application, one place to tune each query | Some boilerplate per aggregate |
| Dapper only | Fastest raw reads | Hand-written SQL for every write; we lose change tracking and migrations |

### Migrations
| Option | ➕ | ➖ |
|---|---|---|
| `Database.Migrate()` when the API starts | Zero setup | Several instances race to migrate; the API needs DDL rights; a failed migration crash-loops the API |
| **One-shot `MedicalCenter.Migrator` console app in its own container** (chosen) | Runs once before the API starts (`depends_on: service_completed_successfully`); only the migrator holds owner/DDL rights; it also creates the `app_user` role from a config secret and seeds data, which a plain EF migration bundle cannot do | One more project and compose service |

## Decision

- **PostgreSQL 18** with **EF Core 10 (Npgsql)**.
- **Specific repositories** in Infrastructure behind interfaces in Application. `SaveChanges` is called once per use case, so there is no separate unit-of-work abstraction.
- **Read path for slot search:**
  - `AsNoTracking()` projections straight to DTOs.
  - Composite indexes such as `slots(location_id, starts_at_utc)` and `doctors(location_id, specialty_id)`.
  - The partial index from ADR-0003 for the availability anti-join.
  - If the load test misses the p95 target, this one query may move to Dapper or compiled queries **without changing its interface**.
- **Migrations:**
  - Generated with EF, **reviewed as SQL** in PRs.
  - Written expand/contract: add a column as nullable, backfill, then enforce in a later migration. No destructive change in the same release that stops using a column.
  - Applied by the `migrator` service.
- **Two database roles:** `app_owner` (migrations, owns tables) and `app_user` (the API; DML only; subject to RLS).
- **Seed data** (3 locations, doctors, users) through an idempotent seeding step in the migrator. The same data feeds the integration tests and the load test.

## Consequences

- **Positive:** every ADR's guarantee lives in the database. Business rules stay testable without EF Core.
- **Negative / accepted risk:**
  - We are tied to Postgres-specific features. Moving to another database would mean redesigning ADR-0002 and ADR-0003; we accept that.
  - Repositories add some boilerplate.
- **Follow-ups:** a CI step that fails if the EF model and the migrations disagree (`dotnet ef migrations has-pending-model-changes`).

## In business terms

A proven, free database that guarantees no double bookings and keeps each clinic's data separate. Schema changes are applied safely, without taking the system down.
