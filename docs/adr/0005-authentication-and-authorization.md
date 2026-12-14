# ADR-0005: Use a slim self-issued JWT with seeded users and policy-based authorization

- **Status:** Accepted
- **Date:** 2026-12-14
- **Deciders:** Tech lead

## Context

- Three roles: Patient, Doctor and Administrator (scoped to one location). Everyone signs in. **Authorization is enforced by the API** (BR-08).
- Out of scope: an external identity provider, patient self-registration and real email/SMS. So there is no password reset, email confirmation or social login.
- Users are seeded. The Angular SPA (day 3) and the load test need a simple way to get a token.

## Options considered

### Option A: ASP.NET Core Identity
- ➕ Battle-tested user store, lockout and 2FA.
- ➖ Most of its features (registration, reset, confirmation, external logins) are out of scope, yet bring about 7 tables and configuration we would have to explain.
- ➖ Its built-in bearer tokens are opaque, not JWT, so we would still write the token issuing.

### Option B: an external identity provider (Keycloak / Entra ID) in compose
- ➕ The production-grade answer. Standard OIDC.
- ➖ Explicitly out of scope, and a heavy container plus realm configuration for a one-week build.

### Option C: a slim custom user store with a self-issued JWT (**chosen**)
- ➕ About 150 lines we can explain line by line. Exactly the features we need.
- ➖ We own the login endpoint, so we must not get hashing or token validation wrong. We mitigate this by reusing framework primitives instead of writing crypto.

## Decision

**Option C:**
- **`users` table:** `id`, `email` (unique), `role`, `location_id?` (admins and doctors), `doctor_id?`, `patient_id?`, `is_active`. A check constraint enforces the shape per role.
- **Password hashes live apart, in `user_credentials`.**
  - The API's database role has **no grant** on that table, and RLS with no policy denies it even if a grant is added by mistake.
  - Login reads **one hash for one e-mail** through `app_login_lookup(email)`, a `SECURITY DEFINER` function with a fixed `search_path`, executable only by `app_user`.
  - A missing filter or a bulk query therefore cannot return every hash.
- **Hashing** with `PasswordHasher<User>` from `Microsoft.Extensions.Identity.Core`, which is Identity's own PBKDF2 implementation. No hand-written crypto.
- **`POST /auth/login`** returns a JWT (HMAC-SHA256, 60-minute lifetime) with the claims `sub`, `role`, `location_id`, `doctor_id` and `patient_id`. It is validated by `Microsoft.AspNetCore.Authentication.JwtBearer` (issuer, audience, lifetime, signing key).
- **Signing key** comes from configuration (environment variable or a git-ignored `.env`), never from the repository. The API refuses to start without it.
- **Authorization:**
  - Role policies (`PatientOnly`, `DoctorOnly`, `AdminOnly`) on endpoints.
  - **Resource rules** in the application layer, e.g. a patient can only cancel their own appointment.
  - **Location scoping** in data access ([ADR-0002](0002-location-partitioning-and-scoping.md)).
- **Login hardening:**
  - The same generic error for an unknown user and a wrong password.
  - Rate limiting on `/auth/login` (`Microsoft.AspNetCore.RateLimiting`).
  - Passwords are never logged.

## Consequences

- **Positive:** a small surface we fully understand. Tokens carry everything the scoping layer needs without an extra database lookup.
- **Negative / accepted risk:**
  - No refresh tokens and no revocation before expiry, so a stolen token works for up to 60 minutes.
  - The token is held in memory by the SPA, not in `localStorage`, which limits exposure to XSS.
  - Both items are recorded in the threat model.
- **Follow-ups:** a migration path to an OIDC provider (backlog). Because the API only consumes claims, swapping the token issuer doesn't touch business code.

## In business terms

Staff and patients sign in with accounts the clinic creates. Each person only reaches their own screens and data. The design can move to the clinic's corporate login later without rewriting the system.
