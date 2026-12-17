# Architecture Decision Records

Each ADR records one decision: the context, the options we considered, what we chose and what it costs us.
ADRs are immutable once **Accepted**. To change a decision, add a new ADR that supersedes the old one and update the status line of the old one.

| # | Decision | Status |
|---|---|---|
| [0001](0001-architecture-style.md) | Modular monolith with layered projects, plus a separate eligibility simulator | Accepted |
| [0002](0002-location-partitioning-and-scoping.md) | Shared database partitioned by `LocationId`, scoping enforced in EF Core and Postgres RLS | Accepted |
| [0003](0003-booking-concurrency.md) | Database-enforced "one active appointment per slot" via a partial unique index | Accepted |
| [0004](0004-eligibility-integration-resilience.md) | Resilience pipeline + hold the slot as *Pending eligibility* with an expiry | Accepted |
| [0005](0005-authentication-and-authorization.md) | Slim self-issued JWT with seeded users and policy-based authorization | Accepted |
| [0006](0006-persistence-and-data-access.md) | PostgreSQL + EF Core with specific repositories; migrations run by a one-shot container | Accepted |
| [0007](0007-time-and-time-zones.md) | Store instants in UTC, generate schedules in each location's time zone | Accepted |
| [0008](0008-audit-trail.md) | Append-only audit trail written by an EF Core interceptor, guarded by the database | Accepted |

New ADR? Copy [template.md](template.md), take the next number, open a PR.
