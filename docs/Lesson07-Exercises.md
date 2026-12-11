# Lesson 07 — Guided Exercises

## 1. Extend eligibility regression coverage

`CancelledEvent_IsUnavailable` (in `RegistrationServiceTests`) seeds a future **Cancelled** Event and a user without a Registration, then calls the real `RegistrationService`.

- **Expected:** the service returns `Unavailable`, and a fresh context counts 0 Registrations for that Event.
- **Command:** `dotnet test CampusEvents.Tests\CampusEvents.Tests.csproj`.
- **Result:** discovered and **Passed** (157 ms) in the 69 / 69 run.

## 2. Exact-start boundary

Both cases use the fixed clock 2026-04-15 12:00 local (16:00 UTC, zone UTC−04). Each sets `StartDateTime = now` exactly.

| Case | Before | Prediction | After (fresh context) | Result |
| --- | --- | --- | --- | --- |
| `ExactStart_Register_IsUnavailable` (service) | Published, Capacity 2, 0 Registrations | `StartDateTime <= now` → `Unavailable` | 0 Registrations | Passed |
| `ExactStart_OwnCancellation_IsRefusedAndRowRemains` (HTTP) | Published, 1 owned Registration | `StartDateTime <= now` → refused | Registration still present; Mine shows "A Registration can be cancelled only before the Event begins." | Passed |

**Why the boundary is strict:** both command paths refuse on `StartDateTime <= now`, so a command that arrives exactly at the scheduled start is already too late. Registration and cancellation are allowed only while `StartDateTime > now`, and neither path changes rows at the boundary.

## 3. Shared capacity invariant

**Invariant:** `CurrentRegistrationCount ≤ Capacity`, always counted from persisted Registration rows.

The scenario is a Published Event with Capacity 20 and 19 Registrations. User U registers while Owner O edits Capacity to 19.

**Protected order 1: Register first**

```text
U: BEGIN IMMEDIATE (lock) ── read Event ── count 19 < 20 ── INSERT ── COMMIT (unlock)
O:      BEGIN IMMEDIATE ── waits ………………………………………………… lock ── count 20 > 19 ── field error ── ROLLBACK
Final: count 20, Capacity 20  ✔
```

**Protected order 2: Edit first**

```text
O: BEGIN IMMEDIATE (lock) ── read Event ── count 19 ≤ 19 ── UPDATE Capacity=19 ── COMMIT (unlock)
U:      BEGIN IMMEDIATE ── waits ………………………………………………… lock ── count 19 ≥ 19 ── Full ── ROLLBACK
Final: count 19, Capacity 19  ✔
```

**Unprotected sequence (no shared lock):**

```text
U: read count 19 ………… INSERT (count 20) ── commit
O:   read count 19 ── check 19 ≤ 19 ✔ ── UPDATE Capacity=19 ── commit
Final: count 20 > Capacity 19  ✘  (both checks passed on stale reads)
```

In both protected orders, each writer rechecks the authoritative count after it gets the lock, so the final state satisfies the invariant. The automated evidence is:

- `RegisterAndCapacityEdit_OrderedWritesPreserveInvariant`, which runs both orders;
- `RegisterAndCapacityEdit_CompetingPostsPreserveInvariant`, which sends simultaneous requests;
- manual Event 49, which ended at 2 / 2.

**Optional challenge:** `CapacityReductionHoldingLock_ThenRegistration_RecountsAndIsFull` (Passed). An editor context opens a transaction and reads the Event and its count of 1. While the editor holds the write lock, a registration task starts. The editor then sets Capacity to 1 and commits. The registration can only begin after that commit, so it recounts and returns `Full`. Final state: count 1, Capacity 1. The test controls the order through the lock itself rather than with arbitrary delays.

## 4. Relational constraint responsibilities

| Invariant | Enforcing layer | Deliberate invalid scenario | Assertion that proves rejection |
| --- | --- | --- | --- |
| One current row per (User, Event) | Unique index `IX_Registrations_UserId_EventId`, plus the service duplicate check for friendly feedback | Insert a second row for the same pair directly | `DbUpdateException` → `SqliteException` 19/**2067** (UNIQUE); still 1 row. Through the service: `Duplicate`, 1 row |
| A Registration must reference an existing Event | FK `FK_Registrations_Events_EventId` | Insert a Registration with `EventId = 999999` | `DbUpdateException` → 19/**787** (FOREIGNKEY); no row added |
| Count never exceeds Capacity | Coordinated count-and-insert transaction (`BEGIN IMMEDIATE`) in Register and Edit | Two users compete for Capacity 1 | `CompetingRequests_ForLastSeat_OnlyOnePersists`: 1 Success, 1 Full, count 1 |
| Event with a current Registration cannot be deleted | Application guard in `DeleteConfirmed`, plus FK `ON DELETE RESTRICT` | Delete the Event directly through EF | `DbUpdateException` → 19/**1811** (SQLite reports a RESTRICT action as SQLITE_CONSTRAINT_TRIGGER); Event and Registration kept. HTTP: `DraftDelete_WithRegistration_IsRefused` |

The new negative assertions are in `RelationalConstraints_RejectInvalidRows` (×3, all Passed). Every scenario runs on a disposable database, and no production data was modified.

**Observed detail:** I first predicted code 787 for the parent delete, and the run failed with *Actual: 1811*. SQLite enforces `ON DELETE RESTRICT` immediately and reports it with the TRIGGER extended code, so the test now expects 1811.

## 5. Migration and repository boundary review

- **Migration:** `20261209014628_AddParticipantRegistrations`.
  - `Up()` creates `Registrations` (`Id`, `UserId`, `EventId`, `CreatedAt`).
  - It adds FKs to `AspNetUsers` and `Events`, both with `ReferentialAction.Restrict`.
  - It creates the index `IX_Registrations_EventId` and the unique index `IX_Registrations_UserId_EventId`.
  - `Down()` drops the table. The earlier migrations are untouched.
  - The snapshot adds only the Registration entity and its two navigations.
- **Applied schema:** `sqlite_master` shows both `ON DELETE RESTRICT` clauses and `CREATE UNIQUE INDEX … ("UserId", "EventId")`. `__EFMigrationsHistory` lists all three migrations.
- **Changed controller actions:**
  - `EventsController`: `Details` now returns the view model; `Edit` POST and `DeleteConfirmed` now run in a transaction with Registration rules; the private helper `LoadOwnedEventForUpdateAsync` was added.
  - `Index`, `Manage`, `Create`, `Publish`, `Cancel`, `Delete` GET and `Edit` GET are unchanged.
  - The `RegistrationsController` is new.
- **Identity:** `AccountController`, the Identity configuration and the seeding are unchanged.
- **Catalog:** the paging and search code is unchanged; Index gained only the alert region.
- **Event ownership:** the owner predicates are kept in every Organizer command.
- **Tests:** they reuse `IsolatedSqliteDatabase` and the fixed UTC−04 clock. 49 inherited cases plus 20 new ones make 69 / 69.
- **`git diff --check`:** no whitespace problems.
- **Staged files:** application, test, migration and docs files only. The helper scripts are excluded. No secrets are staged: the connection string and seed passwords stay in user-secrets.
- **Commit:** recorded as "Lesson 07: Implemented and Verified" on `lesson-07`.
