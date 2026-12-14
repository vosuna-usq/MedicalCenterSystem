# ADR-0001: Build a modular monolith with layered projects, plus a separate eligibility simulator

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- The clinic opens **two more locations next quarter**, so we go from 1 to 3 locations: about 60 specialists and a few thousand patients. That is a small load.
- The team is small. New engineers have to be productive in their first week.
- One external dependency, the insurer's eligibility service, is **slow and unreliable**. It must not take the booking system down with it.
- The time box is one week. A working, well-explained system matters more than infrastructure we would have to operate.

## Options considered

### Option A: microservices (Scheduling, Booking, Patients, Identity)
- ➕ Each service can be deployed and scaled on its own.
- ➖ Booking needs the schedule and the appointment in **one transaction** (one booking per slot). Splitting them means sagas or distributed locks.
- ➖ Several databases, a message broker, service discovery and versioned contracts. That is a lot to operate for 3 locations.
- ➖ Slower onboarding: a new engineer has to run and understand N services.

### Option B: modular monolith in layered projects (**chosen**)
- ➕ One deployable unit and one database transaction for booking, so correctness is simple.
- ➕ Clear boundaries the compiler enforces through project references: Domain ← Application ← Infrastructure / Api.
- ➕ Modules (Scheduling, Booking, Eligibility, Identity) are folders inside each layer. One can be extracted later if a real need appears.
- ➖ All modules scale together. That is acceptable at this load; slot search is the only hot path and it is read-only.
- ➖ The boundaries are kept by convention plus the layer references, so reviews must watch for leaks between modules.

### Option C: a single project with vertical slices
- ➕ Very little ceremony and quick to build.
- ➖ Nothing at compile time stops data-access code from leaking into business rules. That is harder to defend as the team grows.

## Decision

**Option B.** The solution has these projects:

| Project | Responsibility | May reference |
|---|---|---|
| `MedicalCenter.Domain` | Entities, value objects, business rules (BR-01…BR-08), appointment state machine. No framework dependencies. | none |
| `MedicalCenter.Application` | Use cases, DTOs, validation, ports (`IAppointmentRepository`, `IEligibilityClient`, `ICurrentUser`, `IClock`). | Domain |
| `MedicalCenter.Infrastructure` | EF Core/Npgsql, repositories, migrations, eligibility HTTP client with its resilience pipeline, background worker, JWT issuing. | Application |
| `MedicalCenter.Api` | REST controllers, authentication/authorization setup, ProblemDetails, OpenTelemetry, health checks. This is the composition root. | Application, Infrastructure |
| `Eligibility.Simulator` | A stand-in for the external insurer, with fault injection. It is a **separate process** because the real insurer is one. | none |

Other choices in the same decision:
- **REST with controllers.** Controllers give an explicit structure that is easy to review and onboard to. Minimal APIs would also work; this is a team-style preference, not a hard constraint.
- **.NET 10 (LTS)**, although .NET 11 (STS) is available. A clinic system is better served by the 3-year support window than by the newest features.

## Consequences

- **Positive:** booking stays a single ACID transaction. There is one `docker compose up` and one place to debug.
- **Negative / accepted risk:** we cannot scale search separately from writes. If load grows by orders of magnitude, a read replica or an extracted search module is the next step (see the backlog).
- **Follow-ups:** an architecture test (e.g. NetArchTest) that fails the build if Domain references Infrastructure.

## In business terms

One application that is simple to run and change, so the team spends its time on clinic features instead of infrastructure. It can be split later if growth ever requires it.
