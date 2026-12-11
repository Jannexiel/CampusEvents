# CEMS — Production-Readiness Register (Lesson 9)

This register records the operational decisions and the evidence needed to run CEMS safely. It is separate from the SRS acceptance record in `docs/Project1-Traceability.md`. No IDs are invented for SRS requirements here.

- **Prepared:** 2026-12-08 and 2026-12-09, on branch `lesson-09`, by Jannexiel Victoria (application maintainer).
- **Environments:**
  - Local Windows development host with Development SQLite `CampusEvents.db`.
  - Disposable SQLite copies made with `VACUUM INTO` in `%TEMP%` (`cems-l9-err.db`, `cems-l9-token.db`, `cems-l9-restore.db`, `cems-l9-perf.db`).
  - xUnit test hosts, each on an isolated migrated SQLite file.
- **Scope:** no host has been approved and nothing was deployed. Host-dependent checks are marked `BLOCKED—HOST NOT SPECIFIED` or `PENDING — LESSON 10`.

**Status vocabulary:**

- `VERIFIED`
- `NOT VERIFIED`
- `INCONCLUSIVE`
- `NOT APPLICABLE`
- `BLOCKED—HOST NOT SPECIFIED`
- `BLOCKED—POLICY UNDECIDED`

> **Platform adaptation.** The course targets SQL Server/LocalDB, `src/Cems` and `net11.0`. This repository differs in three ways:
>
> - It uses **SQLite** (allowed since Lesson 2).
> - The web project sits at the repository root.
> - It targets **`net10.0`** and is built with the .NET 11.0.100 SDK. EF Core and Identity come from the 10.0.15 line.
>
> SQLite has no logins, principals, `sa`/`sysadmin` or `db_owner`. Rows that depend on SQL Server principals are therefore recorded for the host that Lesson 10 will select, not as locally verified facts.

## 1. Configuration inventory (names and owners only, no values)

| Configuration or asset | Development source | Production owner or source | Required review | Observed locally |
| --- | --- | --- | --- | --- |
| `ConnectionStrings:DefaultConnection` | User secrets (`Data Source=CampusEvents.db`) | Hosting secret store / approved managed identity (Lesson 10 host) | Correct target, encrypted transport, least-privilege account | Tracked `appsettings*.json` contain no connection string. Startup throws when it is missing |
| `SeedAccounts:Organizer:*`, `SeedAccounts:Administrator:*` | Lesson 4 Development-only user secrets | Not deployed; seeding runs only when `IsDevelopment()` | Seeding stays gated by environment | Release publish output contains no secrets (phase A, "secretos en los json publicados: ninguno") |
| `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT` | `Properties/launchSettings.json` (Development) | Host deployment configuration (`Production`) | Expected middleware and error behavior | The local Production run uses the generic 500 handler and HSTS; Development uses the developer page |
| `Application:TimeZoneId` (application time zone) | Optional; falls back to the machine zone | Host config + **policy owner (pending)** | Same interpretation on every server; DST rules | Production without it → startup fails fast (phase B §1; test `Startup_ProductionWithoutTimeZone_FailsFast`). An invalid ID also fails (`Startup_InvalidTimeZoneId_FailsFast`) |
| `AccountRateLimit:PermitLimit` / `:WindowSeconds` | Defaults 5 / 60 (lab values) | Application maintainer + host operator | Approved budget for shared campus NAT | 429 after the budget, with `Retry-After: 60` |
| `Logging:LogLevel:Microsoft.AspNetCore.HttpLogging.HttpLoggingMiddleware` | `Information` in `appsettings.Development.json` | Host operator (sink, access, retention) | Metadata-only fields | Enabled only in Development and in the isolated test hosts |
| Identity application cookie | Identity defaults, `LoginPath=/Account/Login` | Application/deployment owner | HTTPS-only, `HttpOnly`, `SameSite`, lifetime and renewal | Local HTTP Set-Cookie: `path=/; samesite=lax; httponly`. `secure` is not observable over plain HTTP and must be checked on the host |
| ASP.NET Core Data Protection key ring | `%LOCALAPPDATA%\ASP.NET\DataProtection-Keys` (user profile, 4 keys) | Protected persistent storage + key custodian (host) | Survives restart; shared between instances | Cookie still valid after a local restart (phase C §3). The location is the developer profile and is not suitable for production |
| Proxy, TLS, ports, database network access | Kestrel `http://localhost:5299`/https profile; local file | Infrastructure operator | Trusted forwarding sources only; TLS; restricted DB access | No `ForwardedHeaders` configured, so client-supplied `X-Forwarded-For` is not trusted. Status: `BLOCKED—HOST NOT SPECIFIED` |

## 2. Privilege matrix — five authorities

| Authority | CEMS responsibility | Privileges that belong elsewhere | Status in this repository |
| --- | --- | --- | --- |
| Application runtime database principal | Execute EF Core/Identity queries and writes for normal requests | Server administration, schema migration, unrestricted `db_owner`, `sa` | SQLite: the process identity gets file read/write on the `.db`, `-wal` and `-shm` files. There is no DB principal → `NOT APPLICABLE` locally; `BLOCKED—HOST NOT SPECIFIED` for the deployed database |
| Migration/deployment principal | Apply reviewed EF Core migrations during authorized releases (`dotnet ef database update`) | Everyday request processing | Locally the developer runs migrations. The app never migrates or calls `EnsureCreated` at startup (verified in `Program.cs`). Separate deployment identity: `BLOCKED—HOST NOT SPECIFIED` |
| Database instance administrator / DBA | Instance, accounts, backups and restore privileges | Use as the application connection | Host-dependent: `BLOCKED—HOST NOT SPECIFIED` |
| Identity/security authority | Privileged provisioning and role governance | Automatic equivalence with CEMS Organizer/Administrator | **Not separated**: an Administrator can grant itself Organizer (see §6 and the incident playbook). This is documented, not redesigned |
| Data/privacy owner | Registration-data access, retention, disclosure and incident decisions | Authority from knowing a password | Not named: `BLOCKED—POLICY UNDECIDED` (instructor/institution) |

**Runtime-vs-migration exercise (SQLite equivalent):**

- The application never needs DDL at runtime.
- The deployed runtime credential must be tested against real CEMS requests:
  - Identity register/login
  - Category create/edit/delete
  - Registration insert/delete
  - the catalog and roster queries
- A schema change must be refused for that credential.

On SQL Server, this means a runtime user with the exact `SELECT/INSERT/UPDATE/DELETE` grants and no `ALTER`/`CREATE`. It is pending until the Lesson 10 host is known.

## 3. Sessions, cookies, keys and proxy policy

**Cookie (required on the host):**

- `Secure` (HTTPS only)
- `HttpOnly` (observed)
- `SameSite=Lax` (observed)
- Identity default lifetime with sliding renewal; any change is a recorded decision

**Key ring:**

- Persistent, access-restricted storage outside the web root, readable only by the app identity.
- Encrypted at rest using the host mechanism.
- Backed up with the database recovery plan.
- Shared by every instance of the same app.

Local observation: a sign-in cookie issued before a restart still opened `/Registrations/Mine` after the restart (phase C §3).

**Forwarded headers:** enable them only for the host's known proxy addresses. Until then, the rate-limit partition uses the direct connection address.

**HSTS and HTTPS redirection:**

- Both are active outside Development.
- The local HTTP-only Production run logs "Failed to determine the https port for redirect".
- TLS termination must be verified on the host (`PENDING — LESSON 10`).

**Browser response headers:** no CSP, `X-Content-Type-Options` or `Referrer-Policy` is added in this lesson. Review them on the deployed HTTPS response (`PENDING — LESSON 10`).

## 4. Participant data inventory

| Data or association | Used for | Ordinary authorized audience | Exposure surfaces | Retention / decision owner |
| --- | --- | --- | --- | --- |
| `ApplicationUser.DisplayName`, `Email` | Account display, sign-in, roster | Account holder; owning Organizer or Organizer+Administrator roster; Admin user list | Roster page, `/AdminUsers`, DB file, backups, screenshots | Privacy owner — `BLOCKED—POLICY UNDECIDED`. Lesson evidence uses fictional `@example.test` / `@campus.local` accounts |
| Identity role membership, login state | Authorization and governance | Server; Administrators | `AspNetUserRoles`, cookies, security events (IDs only) | Security authority — pending |
| `Event.OrganizerId` | Ownership decisions | Server authorization; management views | DB; security-event target IDs | Kept with the Event |
| `Registration` (user, Event, `CreatedAt`) | Capacity, My Registrations, roster | Participant (own); authorized Organizer | DB, backups | A cancelled Registration is deleted, so there is no hidden history. Post-Event retention: privacy owner, pending |
| Administrator role-management actions | Privilege assignment | Administrators, incident reviewers | Security-event log only (no DB audit table) | Log retention/tamper resistance: host operator, pending |
| SQLite backups, exported diagnostics, student evidence | Recovery, verification | Designated operators/reviewers | `%TEMP%` disposable copies (deleted after the lesson), `.git\*.log` evidence (not committed) | Evidence contains no passwords, cookies or rosters; restore copies are treated as sensitive |

### Security-event schema (implemented)

```text
occurred_at_utc (logger timestamp) | actor_user_id | action | target_type | target_id | outcome | trace_id
"Security action {Action} by {ActorId} on {TargetType}/{TargetId}: {Outcome}; trace {TraceId}"
```

| Action | Where | Outcomes |
| --- | --- | --- |
| `OrganizerGrant` / `OrganizerRemove` | `AdminUsersController` | `Succeeded`, `RejectedAlreadyOrganizer` / `RejectedNotOrganizer`, `Failed` |
| `AdministratorEventCancel` | `AdminController.CancelEvent` | `Succeeded`, `RejectedNotPublished`, `RejectedStarted` |
| `ForeignRegistrationRosterRead` | `EventsController.Registrations` (dual-role reading a foreign Event) | `Succeeded` |
| `RegistrationRosterRead` | same, ordinary foreign/missing | `DeniedNotFoundOrForeign` |
| `SignIn` | `AccountController.Login` | `Failed` (actor `anonymous`, no email) |

The actor always comes from `_userManager.GetUserId(User)`; a forged `ActorId` form field is ignored (phase B §2). There are no participant names or emails, passwords, cookies or connection details.

## 5. Static asset delivery (observed)

- `Program.cs` keeps `UseStaticFiles()`. This course's Lesson 2 never introduced `MapStaticAssets()`/`WithStaticAssets()`, so no endpoint-based asset delivery exists to retain, and none was added; the lesson says to preserve the existing pipeline. No second default route was added.
- Observed on the local Development run (phase C §3, 2026-12-09):
  - **Rendered link:** `/css/site.css?v=33A734QGh6Bc1Kg85qCvQf1rIYVdn3CBROtkmawwT28`, a content-based query-string fingerprint from `asp-append-version`.
  - **First GET** (sent with `Accept-Encoding: gzip, br`) → 200, 7 773 bytes.
  - **Headers:** `ETag: "1dd87823bd065dd"`, no `Cache-Control`, no `Content-Encoding` (no compression).
  - **Conditional GET** with `If-None-Match` → **304 Not Modified**.
- **Interpretation:** there is no long-lived `immutable` caching and no precompressed delivery. Changed CSS gets a new `?v=` value, and unchanged CSS revalidates with 304.
- **Decision:** caching policy and compression are production optimizations, not SRS requirements. Evaluate them on the approved host in Lesson 10 (`PENDING — LESSON 10`).

## 6. Dependency and release record (`OPS-SUPPLY`)

**Tooling (2026-12-08):**

- .NET SDK 11.0.100
- Runtimes NETCore/AspNetCore 10.0.15 and 11.0.0
- `dotnet-ef` 10.0.2
- Windows 10.0.26300

**Direct packages (CampusEvents):**

- `Microsoft.AspNetCore.Identity.EntityFrameworkCore` 10.0.15
- `Microsoft.EntityFrameworkCore.Sqlite` 10.0.15
- `Microsoft.EntityFrameworkCore.Design` 10.0.15

**Tests (CampusEvents.Tests):**

- `Microsoft.NET.Test.Sdk` 17.14.1
- `xunit` 2.9.3
- `xunit.runner.visualstudio` 3.1.4
- `Microsoft.AspNetCore.Mvc.Testing` 10.0.15
- `Microsoft.Extensions.TimeProvider.Testing` 10.11.0

The full transitive list is in the phase A log (`dotnet list package --include-transitive`).

**Vulnerability audit:**

- Command: `dotnet list <project> package --vulnerable --include-transitive` for both projects.
- Source: `https://api.nuget.org/v3/index.json`.
- Result: "has no vulnerable packages given the current sources" for **CampusEvents** and **CampusEvents.Tests**.
- Findings: none, so no decision is needed. Next review: before the Lesson 10 deployment.

**Release inputs:**

- `git ls-files` contains no `.db` files, exports or secrets. The tracked config files are `appsettings.json`, `appsettings.Development.json`, `launchSettings.json`, `.vscode/settings.json` and `dotnet-tools.json`, none with credentials.
- `artifacts/`, `publish/`, `test-results/`, `*.trx` and `cems-release.zip` are ignored.

**Release artifact:** `dotnet publish CampusEvents.csproj -c Release -o artifacts\CampusEvents-Release`, 48 files. The source commit and SHA-256 are recorded in `docs/Operations-SOP.md` §Release record.

## 7. Time-zone and DST policy

| Item | Decision / evidence | Status |
| --- | --- | --- |
| Clock abstraction | `ApplicationTimeProvider` keeps `GetUtcNow()` from the injected clock and sets `LocalTimeZone` to the configured zone, so every existing `GetLocalNow().DateTime` comparison uses the application zone, not the host zone | VERIFIED (tests `ApplicationClock_UsesConfiguredZone_NotHostZone`, `ApplicationClock_PublishBoundary_OnHostWithDifferentZone` ×3) |
| Startup validation | Production requires `Application:TimeZoneId`; an invalid ID fails at startup | VERIFIED (2 tests + phase B §1) |
| DST behavior | Conversion follows the zone's rules: a nonexistent local time in the spring-forward gap is never "now"; in the repeated hour, `now` maps to the zone's current offset. `ApplicationClock_DstZone_FollowsTheZoneRules_GapAndOverlapArePolicyDecisions` records that behavior | VERIFIED for the mechanism |
| Which zone CEMS uses, and how gap/overlap Event times are treated | Not decided; it must not be inferred from a student machine | **BLOCKED—POLICY UNDECIDED** (owner: instructor/institution policy owner) |
| Security-event timestamps | Written by the logging provider; the host sink must record UTC | PENDING — LESSON 10 |

## 8. Operational control register

| Control ID | Owner | Environment and artifact | Check / observation | Status | Decision or next action |
| --- | --- | --- | --- | --- | --- |
| `OPS-ACCOUNT` — abuse prevention and Identity policy | Application maintainer (J. Victoria) | `Program.cs` policy `account-post`; `[EnableRateLimiting]` on the Login/Register POSTs; tests `AccountPosts_RateLimit_AllowsThenRefuses429_ThenRecovers`, `AccountPolicy_AppliesToAccountFormsOnly_NotEventRegistration`; local Production host | Login 200, 200, 200 → **429** with `Retry-After: 60` and the generic message. An exhausted Register valid create → 429 and no user row. GET navigation still 200. A new window or partition is allowed again. Event `Registrations/Register` is not limited | VERIFIED (local) | Lab budget 5/min per path+address. `lockoutOnFailure:false` kept, so there is no account lockout, and the sign-in message is generic and non-enumerating. Production budget: host operator with campus NAT data, `BLOCKED—HOST NOT SPECIFIED` |
| `OPS-HTTP-LOG` — metadata-only request diagnostics | Application maintainer / host operator | `AddHttpLogging` (method, path, status, duration; `CombineLogs`); `UseHttpLogging()` before `UseExceptionHandler`; test `HttpLogging_RecordsMetadataForGet429And500_WithoutSensitiveValues`; local Production console | 32 entries, including GET `/` 500, GET `/Events` 200 and POST `/Account/Login` 429, each with duration. 0 occurrences of the password, token, cookie name, query value or emails | VERIFIED (local) | Host sink, access and retention: `BLOCKED—HOST NOT SPECIFIED`. The route path still contains IDs, so restrict log access |
| `OPS-PRIV` — database and privileged-identity separation | Deployment operator / DBA / security authority | §2 matrix | SQLite has no principals. The app never migrates at startup. Administrator self-grant possible | `NOT APPLICABLE` locally / `BLOCKED—HOST NOT SPECIFIED` | Lesson 10: distinct runtime and migration identities on the selected DB; test that the runtime cannot alter the schema |
| `OPS-SECRETS` — secret, session and proxy protection | Host operator | §1/§3; user secrets; publish output scan | No secrets in tracked files or the publish JSON. Cookie `httponly; samesite=lax`. Ticket survives a local restart | NOT VERIFIED (host) | Key-ring storage/custodian, `Secure` cookie, TLS, forwarded headers on the host: Lesson 10 |
| `OPS-DATA` — data inventory and security events | Data/privacy owner (not named) | §4; test `SecurityEvents_UseServerResolvedActor_AndNeverContainRosterOrSecrets`; phase B security events | 7 events captured with server-resolved actor IDs. Forged `ActorId` ignored. No emails, passwords or connection data. Denied roster → 404 without data | VERIFIED (local mechanism) / `BLOCKED—POLICY UNDECIDED` (retention) | The privacy owner must decide roster/backup/log retention |
| `OPS-SUPPLY` — advisory and artifact audit | Release maintainer (J. Victoria) | §6; `Operations-SOP.md` release record | No vulnerable packages (nuget.org). Commit + SHA-256 recorded | VERIFIED | CI 2026-12-10: run #1 passed (119/119, Release ZIP SHA-256 `B0814CC4…8741`). Run #2 with an intentional failing test failed and produced no Release artifact (see `Operations-SOP.md`). A branch rule requiring CI is optional ("where available") and not configured |
| `OPS-RECOVERY` — backup, SOP, runbook and playbook | Backup operator / operations / security owner | `docs/Operations-SOP.md`, `docs/Recovery-and-Incident-Response.md`; isolated SQLite restore | Restore copy matched the recovery point (Events 58, Registrations 9, users 16, roles 2, user-roles 6, Categories 4, migrations 4). `integrity_check` ok, `foreign_key_check` empty. App served the restored DB | VERIFIED (local rehearsal) | RPO/RTO and backup encryption/custody: `BLOCKED—POLICY UNDECIDED` / host |

## 9. Readiness decision

| Control | Responsible owner | Evidence/location | Decision or outstanding action |
| --- | --- | --- | --- |
| HTTP/account abuse control | Application maintainer | HTTP tests + phase B §2 | Lab budget verified. The production budget needs the host operator |
| Application and database privileges | Deployment operator / DBA | §2 | Blocked until the Lesson 10 host/database is chosen |
| Authentication sessions and key ring | Host security owner | §3, phase C §3 restart observation | Persistent protected key ring required on the host |
| Participant information | Data/privacy owner | §4, redaction checks | Retention/access policy undecided |
| Database recovery | DBA/backup operator | `Recovery-and-Incident-Response.md` rehearsal | Mechanism rehearsed locally. RPO/RTO undecided |
| Incident response | Security/operations owner | Playbook + tabletop (`docs/Lesson09-Exercises.md`) | Owners to be named by the instructor/institution |

**Decision (2026-12-09):** the Release artifact is **ready for handoff to Lesson 10 deployment**. It must **not be promoted to a public production host** until the BLOCKED items above have named owners and decisions. `AC-012` remains PARTIAL.
