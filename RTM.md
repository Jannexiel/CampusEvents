# CEMS — Requirement Traceability Matrix (RTM)

**Project:** Campus Events Management System (CEMS), COMP2052 Project 1.
**Baseline:** approved SRS v1.4.0 (including CR-005), acceptance criteria `AC-001`–`AC-013`.
**Status date:** 2026-12-11.
**Deployed URL:** <https://cems-jannexiel.azurewebsites.net>.
**Current release:** `main`, deployed by [CEMS Azure Deploy](https://github.com/Jannexiel/CampusEvents/actions/workflows/cems-deploy-azure.yml).

This file is the consolidated matrix: one row per requirement group with its final status. The detailed, dated evidence stays in:

- [`docs/SRS-Traceability.md`](docs/SRS-Traceability.md): Lessons 5–8 (per-lesson manual and browser records).
- [`docs/Project1-Traceability.md`](docs/Project1-Traceability.md): Lesson 9 reconciliation (local, Production-mode, concurrency, performance) and the Lesson 10 cloud-deployment evidence.
- [`docs/Production-Readiness.md`](docs/Production-Readiness.md): operational controls (`OPS-*`) and the Azure host decisions (§10).

**Status legend:** VERIFIED FOR LESSON SLICE (bounded behavior observed), PARTIAL (part of the scope observed or an open finding), IMPLEMENTED—UNVERIFIED, DEFERRED, PLANNED, FAILED.

**Evidence sources used below:**

- **T:** automated tests in `CampusEvents.Tests/`. 127 tests: 119 relational/HTTP on SQLite plus 8 SQL Server provider tests, which run when `CEMS_TEST_SQLSERVER` is set (CI uses LocalDB).
- **L:** local manual and browser checks from Lessons 5–9.
- **A:** live checks on the Azure deployment from Lesson 10.

## Use cases and functional requirements

| Requirement | Implementation | Verification / evidence | Status |
| --- | --- | --- | --- |
| `UC-001`, `FR-SRH-001`–`FR-SRH-009`, `AC-001` (browse, search, filter, page, details) | `EventsController.Index` / `Details`, `EventSearchViewModel`, Index/Details views | **T:** pagination, search + Category, chronological order, invalid paging 400, Details 404/availability. **L:** Development catalog. **A:** 12 Published Events: "Showing 1–10 of 12", Category filter, 10/25/50 page size, Details with capacity/remaining, unknown id 404 | VERIFIED FOR LESSON SLICE |
| `UC-002`, `FR-ACC-001`–`FR-ACC-007`, `AC-002` (account, login, protected access, logout) | `AccountController` (rate limited), ASP.NET Core Identity, auth cookie | **T:** auth challenges and roles. **L:** `ReturnUrl` round trip, logout. **A:** new account registered, generic "Invalid login attempt.", anonymous protected page → Login with `ReturnUrl` | VERIFIED FOR LESSON SLICE |
| `UC-003`, `UC-004`, `FR-REG-001`–`FR-REG-008`, `AC-004` (register, my registrations, cancel) | `RegistrationService`, `RegistrationsController`, `EventWriteLock` | **T:** service and HTTP tests, last-seat and duplicate cases (SQLite and SQL Server). **L:** capacity-1 run, "No places". **A:** Participant registered (remaining 1 → 0), listed in My Registrations, duplicate POST → "You are already registered", count unchanged | VERIFIED FOR LESSON SLICE |
| `UC-005`, `FR-EVT-001`–`FR-EVT-011`, `BR-EVT-001`–`BR-EVT-010`, `AC-003` (Organizer event lifecycle) | Event forms, owner-scoped lifecycle in locked transactions | **T:** lifecycle tests (Lessons 5–6) plus 10 cross-workflow cases. **L:** invalid form, Draft → Published → Cancelled, Draft deletion. **A:** Create (Draft) → Publish → visible in catalog | VERIFIED FOR LESSON SLICE |
| `UC-006`, `FR-REG-009`, `FR-REG-010`, `AC-006` (Event registrations roster) | Roster action: Organizer role AND (owner OR Administrator) | **T:** oversight, links, dual role, foreign-owner 404. **L:** Organizer A → B's roster 404. **A:** owner roster shows the participant, count and remaining; Participant → refused | VERIFIED FOR LESSON SLICE |
| `UC-007`, `UC-008`, `FR-ADM-001`–`FR-ADM-007`, `AC-007` (Administrator) | `AdminController`, `AdminUsersController`, `AdminCategoriesController`; locked and logged cancel | **T:** Admin tests. **L:** cross-owner cancel keeps `OrganizerId`. **A:** grant Organizer, Category create, duplicate "ACADEMIC" refused, in-use delete refused, cross-owner list, Cancel Event → Cancelled and removed from catalog | VERIFIED FOR LESSON SLICE |
| `BR-REG-002`–`BR-REG-004`, `BR-EVT-009`, `BR-CAT-001`–`BR-CAT-002`, `AC-005` (data rules) | Unique `(UserId, EventId)`, FKs, unique Category name (SQLite `NOCASE`, SQL Server case-insensitive collation), transactions | **T:** relational constraint tests on SQLite and SQL Server (unique registration, category case variant, referenced category delete, last seat, write lock). **A:** duplicate category and duplicate registration refused | VERIFIED FOR LESSON SLICE |

## Non-functional requirements

| Requirement | Implementation | Verification / evidence | Status |
| --- | --- | --- | --- |
| `NFR-REL-001`, `AC-008` (persistence) | EF Core migrations (SQLite history and SQL Server history `20261211004534_InitialSqlServer`) | **L:** restart and restore rehearsal. **A:** data and sign-in survived two `az webapp restart` and two pipeline redeploys | VERIFIED FOR LESSON SLICE |
| `NFR-REL-002`, `NFR-REL-003` (integrity, no over-booking) | Transactions, constraints, locked writers (`BEGIN IMMEDIATE` / `UPDLOCK, HOLDLOCK`) | **T:** concurrency and last-seat tests on both providers. **L:** refusals leave rows unchanged | VERIFIED FOR LESSON SLICE |
| `NFR-SEC-001` (authorization) | Role and owner guards | **T:** route/role tests and regression exercise. **A:** Participant refused on Admin, roster and Organizer pages | VERIFIED FOR LESSON SLICE |
| `NFR-SEC-002` (passwords) | Identity hashing and password policy | Configuration review; passwords absent from HTTP logs, security events and Azure logs | VERIFIED FOR LESSON SLICE |
| `NFR-SEC-003` (anti-forgery) | `[ValidateAntiForgeryToken]` on every POST | **T:** missing-token tests. **L:** tokenless POST → 400 | VERIFIED FOR LESSON SLICE |
| `NFR-SEC-004` (secrets) | User secrets locally; Azure App Service settings; GitHub OIDC (no client secret) | Repository and publish-output scans clean; runtime connection only in App Service settings | VERIFIED FOR LESSON SLICE |
| `NFR-SEC-005`, SRS §11, `AC-009` (safe errors) | `UseExceptionHandler("/Home/Error")`, generic error view, `no-store` | **T:** non-Development fault test. **L:** Production-mode fault, no stack trace. **A:** 404 for unknown resources; no live fault injected | PARTIAL |
| `NFR-PER-001`, `NFR-PER-002` (performance, efficient queries) | Filtered `IQueryable`, count, ordered `Skip/Take`, projection | **L:** 500 Events / 2,000 Registrations, local medians in milliseconds; EF log shows two SQL statements per catalog page | VERIFIED FOR LESSON SLICE (local) |
| `NFR-USA-001`–`NFR-USA-004` (usability) | Role navigation, feedback, confirmations | **L:** browser records. Observations: the 429 page has no navigation; `/Account/AccessDenied` returns 404 (page removed in Lesson 5) | PARTIAL |
| `NFR-ACC-001`–`NFR-ACC-003` (accessibility) | Labels, headings, keyboard, paging state | **L:** browser and keyboard checks. Known: `button-primary` focus outline is white on white | PARTIAL |
| `NFR-COM-001`, `NFR-COM-002` (browsers, widths) | Razor views and project CSS | **L:** Edge and Chromium-based built-in browser, desktop and 375 px | PARTIAL |
| `AC-011` (combined NFR) | All NFR rows above | Open items: Secure flag on the antiforgery cookie on the Azure host, focus outline, usability observations | PARTIAL |

## Delivery criteria

| Requirement | Implementation | Verification / evidence | Status |
| --- | --- | --- | --- |
| `AC-010` (automated tests) | `CampusEvents.Tests/` | CI: 127/127 passed (PR #3, #4, #5 and every deploy run). Local: 119 passed + 8 skipped without `CEMS_TEST_SQLSERVER`; 127/127 with it | VERIFIED FOR LESSON SLICE |
| `AC-012` (CI/CD release) | `.github/workflows/cems-ci.yml` (CI), `.github/workflows/cems-deploy-azure.yml` (CD, OIDC) | Failing-test gate demonstrated (Lesson 9, CEMS CI #2). Manual Azure deploy (commit `5fe0d93`). Pipeline deploy: CEMS Azure Deploy #2 (`c15886e`) and #3 (`d565e4c`) succeeded: CI → checksum → OIDC login → ZIP deploy → HTTPS smoke test | VERIFIED FOR LESSON SLICE |
| `AC-013` (reproducible instructions) | `README.md` | Clone, restore, build, test (`CampusEvents.sln`), migrations, configuration, deployment and live URL documented | VERIFIED FOR LESSON SLICE |
