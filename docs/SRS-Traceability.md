# CEMS — SRS Traceability Record

## Lesson 05 — Organizer Event Forms, Validation, and Ownership

**Execution date:** 2026-12-08 · **Branch:** `lesson-05`

**Evidence sources**

- `dotnet build` — Build succeeded, 0 warnings, 0 errors.
- `dotnet test CampusEvents.Tests` — **22/22 passed** (9 catalog cases in `EventsControllerTests`, 13 Organizer cases in `OrganizerEventHttpTests`: R1–R5 plus the two guided-exercise tests).
- Manual verification matrix against the Development database (`http://localhost:5299`, seeded Organizer `seed-organizer-001`) — **41/41 scenarios as expected**.
- Browser verification (labels, keyboard focus, narrow viewport, CSS loading) — see the browser section below.

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Observed result (2026-12-08) | Status | Notes |
| --- | --- | --- | --- | --- | --- |
| `UC-005`, `FR-EVT-001–003` | `EventsController.Create`, `EventInputModel`, `Create.cshtml` | R2 `Create_ValidPost_ForcesAuthenticatedOwnerAndDraft`; manual "Valid Create" and "Refresh after Create" | Redirect to `/Events/Manage`; new row owned by the signed-in Organizer, `Status = Draft`, `CreatedAt` = application clock; forged `OrganizerId`/`Status`/`CreatedAt` ignored; appears once after refresh; not in public catalog | `PARTIAL` | Draft creation and server-assigned ownership implemented; additional UC-005 management behavior remains tracked |
| `FR-EVT-005`, `BR-AUT-002` | `Manage`, `Manage.cshtml` | R1 `Manage_RealRoleAndOwnerScoping_IsEnforced`; manual Participant/Organizer Manage requests | Anonymous → Login; Participant → `/Account/AccessDenied`; Organizer sees own Draft/Published/Cancelled and not the rival Draft | `IMPLEMENTED—VERIFIED` | Owner-scoped query and role restriction |
| `FR-EVT-004`, `BR-EVT-001`, `BR-EVT-003–004` | `EventInputModel`, Category lookup, Create/Edit POST | R3 (required, whitespace, chronology, capacity, unknown Category); exercise test `Create_EndEqualsStart_IsRejectedAtExactBoundary`; manual invalid Create scenarios | Specific feedback for each rule; valid companion values retained; Category options rebuilt; Event count unchanged (6 → 6) | `PARTIAL` | Field, time, capacity, and Category validation implemented for Draft Create/Edit |
| `FR-EVT-006`, `BR-AUT-004` | Edit GET/POST with ownership and Draft predicates | R4 (foreign, Published, Cancelled — GET and POST); R5 owned Draft valid + invalid; exercise test `Tampering_ForeignRouteIdAndForgedCreateFields_AreRejectedOrIgnored`; manual Edit scenarios | Owned Draft edit persists approved fields only; invalid Edit leaves row unchanged; foreign/Published/Cancelled GET and POST return 404 with rows unchanged | `PARTIAL` | Owned-Draft Edit implemented; the wider FR-EVT-006 lifecycle scope remains tracked |
| `NFR-SEC-003`, `NFR-REL-001–002` | Antiforgery, guarded assignments and save | Tokens obtained from server-rendered forms in every POST test; R3/R4/R5 before/after row snapshots | Valid writes persist; every rejected mutation leaves rows unchanged | `IMPLEMENTED—VERIFIED` | Cross-feature security and reliability remain continuing obligations |
| `NFR-USA-002`, `NFR-ACC-001–003`, `NFR-COM-002` | Organizer Razor views and stylesheet | Retained values verified by R3/R5 and manual scenarios; browser check of focus, labels, narrow viewport | Every control labelled; visible keyboard focus; no horizontal scrolling at 375 px or 1280 px; invalid submission shows inline and summary errors with all values retained; only `css/site.css` loaded | `IMPLEMENTED—VERIFIED` | Accessible form recovery |
| `FR-SRH-009`, `FR-ACC-001–007`, `AC-010` | Inherited catalog, Identity and cumulative test suite | `EventsControllerTests` (9 cases); manual catalog and authentication regression | Search, Category filter, 10/25/50 page sizes, page clamping, 400 for unsupported page size, Details 200/404; Register, generic invalid login, POST-only Logout (GET → 405), `/Participant` protected | `PARTIAL` | Retained catalog and account contracts |

### Manual verification matrix — observed results

| Scenario | Observed result |
| --- | --- |
| Participant requests `/Events/Manage` | 302 → `/Account/AccessDenied`; no "Organizer Events" link |
| Organizer requests `/Events/Manage` | 200, "Manage My Events", Organizer link and role label |
| Manage list | 6 owned Events listed (Draft, Published, Cancelled); only the Draft has Edit. Second-owner case verified by R1 (Development seed has one owner) |
| Missing required Create value | 200, "The Title field is required", other values retained, no row inserted |
| End ≤ Start | 200, "End date and time must be after the start date and time." for End before and equal to Start, no row inserted |
| Capacity ≤ 0 | 200, "Capacity must be greater than zero." for 0 and −5, no row inserted |
| Nonexistent Category ID | 200, "Select an existing Category." for 9999, no row inserted |
| Valid Create | 302 → `/Events/Manage`; new Draft (Id 7) listed; not shown in public catalog |
| Refresh after Create | Event present exactly once |
| Owned Draft Edit GET | 200 with stored values |
| Invalid owned Edit POST | 200 with chronology error and attempted title; stored title unchanged |
| Valid owned Edit POST | 302 → `/Events/Manage`; title and capacity updated; still Draft |
| Another owner's Event ID | 404 (nonexistent ID in Development; foreign-owner GET/POST verified by R4 and the tampering exercise) |
| Published/Cancelled Edit ID | Published Event 1: GET 404, POST 404, public Details unchanged. Cancelled verified by R4 |
| Public catalog regression | All checks passed (see table above) |

> **Environment note:** this project uses SQLite (allowed since Lesson 2), so the isolated test fixture is `IsolatedSqliteDatabase` (unique temp database per test, migrated with `MigrateAsync()`, deleted on cleanup) instead of the SQL Server LocalDB fixture.

### Browser verification

Built-in browser, signed in as the seeded Organizer, 2026-12-08.

| Check | Observed result |
| --- | --- |
| 1. Narrow viewport (375×812) on Manage, Create, Edit | No horizontal scrolling on any page. Manage metadata stacks to one column (`.event-meta` grid 310 px) and the Edit link spans the card width; Create/Edit actions stack (`flex-basis: 100%`). |
| Wide viewport (1280×800) on Manage | Label/value pairs aligned in two columns (112 px / remainder); Create Event button beside the heading; no overflow. |
| 2. Keyboard (Tab / Shift+Tab) | Navigation links, Logout, Title, Description, Category, Location, Start, End, Capacity, Save Draft and Cancel all reachable in order; Shift+Tab moves back. Focus is visible on every control: shared `:focus-visible` outline (3 px #7aa7e8) on links, buttons, inputs and select; Description (textarea) shows the browser's default focus ring because the lesson's shared rule does not list `textarea`. |
| 3. Labels and error placement | Every Create/Edit control has an associated `<label for>`: Title, Description, Category, Location, Start date and time, End date and time, Capacity. Server errors appear in the summary and next to the field (`End date and time must be after the start date and time.` under End). |
| 4. Invalid request that reaches the server, then corrected | Start 2:00 PM / End 1:00 PM submitted from the form → same page with chronology error; Title, Description, Category, Location, Start, End and Capacity all retained. End corrected to 4:00 PM and resubmitted → redirect to Manage with the new Draft "Campus Robotics Showcase" (Id 8) and an Edit link; Edit form reloads the saved values. |
| 5. Network | Only `css/site.css` requested; no other stylesheet and no JavaScript files. |

## Lesson 06 — Event Lifecycle, Business Rules, and Protected Mutations

Evidence recorded 2026-12-08 on branch `lesson-06`: `dotnet build` (0 warnings, 0 errors), `dotnet test` **49 / 49 passed** (cumulative suite, fixed clock 2026-04-15 16:00 UTC in a UTC−04 zone, isolated SQLite database per test), manual matrix **39 OK / 0 FAIL** against the Development database, and built-in browser checks.

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-005`, `FR-EVT-007`, `BR-EVT-002` | `EventsController.Publish`, Manage POST form, injected clock | `Publish_OwnedFutureDraft_UpdatesStateAndPublicDiscovery`; `Publish_RejectedStatesOrTimes_NeverWrite` ×4; `Publish_StartBoundaryAroundFixedNow` (−1 s, 0, +1 s); foreign-ID tests; manual: Id 9 status 0 → 1 with other columns identical, Id 35 (past start) refused and unchanged, repeated Publish refused | VERIFIED FOR LESSON SLICE | Refusal uses `StartDateTime <= now` from `TimeProvider` |
| `FR-EVT-008`, `BR-EVT-005`, `FR-SRH-001–002`, `FR-SRH-009` | Inherited Index `search/categoryId/page/pageSize` query | Publish test asserts public discovery; catalog regression tests (`EventsControllerTests`); manual: 26 Published "L6" Academic Events at page size 25 → Page 1 of 2, Next/Previous keep search, Category and page size | VERIFIED FOR LESSON SLICE | 10/25/50 page sizes and ordering retained |
| `FR-EVT-009`, `BR-EVT-006` | `EventsController.Cancel`, Manage POST form | `Cancel_RefusesIneligibleStateOrStart` ×4; `Cancel_StartBoundaryAroundFixedNow` (−1 s, 0, +1 s); ownership tests; manual: Id 9 1 → 2 with Id and other columns unchanged; Draft (Id 36), Cancelled (Id 9) and started (Id 37) refused | VERIFIED FOR LESSON SLICE | Row compared before/after each refusal |
| `FR-EVT-010`, `FR-SRH-008`, `BR-EVT-007` | Persisted Cancelled state; Details accepts Published/Cancelled only | Publish/Cancel tests; manual: `/Events/Details/9` → 200 with "This Event has been cancelled.", catalog search excludes it, republish refused | VERIFIED FOR LESSON SLICE | Cancelled is terminal; Draft Details stays 404 |
| `FR-EVT-011`, `BR-EVT-008` | Delete confirmation GET; guarded `DeleteConfirmed` POST | `Delete_ConfirmationGetIsSafe_AndPostDeletesDraft`; `Delete_RefusesPublishedCancelledAndForeign` ×3; manual: GET no write, Keep Event safe, POST removed the disposable Draft (rows 38 → 37), Published Id 10 and Cancelled Id 9 refused | PARTIAL | Requires a current-Registration count check |
| `FR-EVT-004`, `FR-EVT-006`, `BR-EVT-009–010` | Draft/Published Edit GET/POST; input/Category validation; Cancelled rejection | `Edit_Published_ValidAndInvalidChanges`; `Edit_CancelledIsRefused`; `Edit_ForeignOrIneligibleEvent_DoesNotMutate`; manual: Id 10 title, Location (Science Hall) and Capacity 55 updated, owner/status/CreatedAt kept, forged `Status`/`OrganizerId` ignored; invalid Category and end-before-start → no change | PARTIAL | Requires an authoritative current-Registration count and capacity floor |
| `FR-EVT-005`, `FR-ACC-006`, `BR-AUT-001–002`, `BR-AUT-004` | Owned Manage and per-action role/ownership checks | `Lifecycle_ForeignOwnerCannotMutate` ×2; `ForgedOwnership_AcrossLifecycleCommands_IsRefused`; manual: Organizer B → 404 for Publish, Cancel, DeleteConfirmed and Edit on Organizer A's Events, rows unchanged | PARTIAL | Organizer endpoints secured; the SRS also covers Participant and Administrator endpoints |
| `NFR-SEC-001`, `NFR-SEC-003` | Role and owner guards; POST antiforgery | `LifecyclePosts_RequireRoleAndAntiforgery` ×4; manual: anonymous → 302 login, Participant → 302 AccessDenied, POST without token → 400, no state change | VERIFIED FOR LESSON SLICE | Checks are server-enforced without any UI control |
| `NFR-USA-003–004`, `NFR-ACC-001–003` | Delete confirmation View; status/error messages; semantic controls and CSS | Browser checks below; Exercise 4 change (`Not completed:` label) | VERIFIED FOR LESSON SLICE | Destructive control labelled "Permanently Delete Draft"; errors announced with `role="alert"` |
| `NFR-REL-001–002`, `AC-003`, `AC-005`, `AC-009–010` | Guarded mutations, persisted Event entity, cumulative test suite | 49/49 tests; SQL row snapshots before/after in every manual scenario | PARTIAL | Registration/capacity coverage still required by the SRS |

### Manual verification matrix — observed results

| Scenario | Observed result |
| --- | --- |
| Publish a future Draft | Id 9 "L6 Campus Robotics Forum": POST → 302 Manage, "…was published.", status 0 → 1, other columns identical |
| Published discovery with existing pagination | 26 matching Published Events, page size 25 → Page 1 of 2; Next/Previous keep search, Category and page size |
| Refuse nonfuture publication | Id 35 (start in the past): "A Draft Event can be published only before its start date and time."; row unchanged |
| Refuse repeated Publish | Second POST to Id 9: "Only a Draft Event can be published."; still Published |
| Cancel a future Published Event | Id 9: status 1 → 2, Id and other columns unchanged, "…was cancelled." |
| Cancelled direct Details | `/Events/Details/9` → 200 with cancellation notice; not in catalog search |
| Refuse invalid cancellation | Draft Id 36, Cancelled Id 9, started Id 37: each refused, no status change or deletion |
| Safe deletion confirmation | Delete GET on owned Draft shows title, status and irreversibility warning; Keep Event returns to Manage; row kept; `DeleteConfirmed` GET → 405 |
| Confirm Draft deletion | Permanently Delete Draft → 302 with feedback; that Id absent; rows 38 → 37, others kept |
| Reject wrong-state deletion | Published Id 10 and Cancelled Id 9: GET 404, POST refused, status unchanged |
| Published Edit | Id 10: title, Location, Capacity 55 updated; forged Status/OrganizerId ignored; owner, Published, CreatedAt kept |
| Invalid Published Edit | Nonexistent Category and end-before-start: validation feedback with values and Category options; no change |
| Reject Cancelled Edit and republish | Edit GET/POST and Publish on Id 9 refused; no change |
| Enforce ownership | Organizer B (`organizer-b-l6@campus.local`) → 404 on Publish, Cancel, DeleteConfirmed, Edit for Organizer A's Draft/Published; rows unchanged |
| Authentication and forgery | Anonymous → 302 login; Participant → 302 AccessDenied; Organizer without token → 400; no change |
| Retain authentication and Create | Register, Login, generic invalid login, POST Logout, Create validation, server-assigned Draft owner/status OK |
| Retain catalog and Details | 10/25/50, ordering, search retention, invalid page size → 400, Draft and missing Details → 404 |

> **Environment notes:** SQLite (`IsolatedSqliteDatabase`) replaces the SQL Server fixture; a GET to the POST-only `DeleteConfirmed` returns 405 on this host (asserted per the troubleshooting table, no mutation); Manage keeps the Location row from the Lesson 5 exercise.

### Browser verification

Built-in browser, signed in as the seeded Organizer, 2026-12-08.

| Check | Observed result |
| --- | --- |
| Manage controls | 108 links/buttons, none without an accessible name; every lifecycle form is POST with an antiforgery token and a labelled button (Publish, Cancel Event, Delete Draft) |
| Keyboard on Delete | Tab → "Permanently Delete Draft" (`:focus-visible`, 3 px solid outline) → "Keep Event" (same outline) |
| Destructive language | h1 "Delete Draft Event"; warning "…cannot be undone here."; button "Permanently Delete Draft" (`button-danger`) |
| Notices | Success: `role="status"` with "Success:" label; redirected error: `role="alert"` |
| Narrow viewport 375×812 | Manage and Delete: no horizontal scrolling; `.event-actions` wraps; buttons stack |
| Desktop | No overflow; viewport reset to desktop after testing |

## Lesson 07 — Participant Registration, Capacity, and Reliability

Evidence recorded 2026-12-08 on branch `lesson-07`:

- **Migration:** `AddParticipantRegistrations` was generated with `dotnet ef migrations add`, inspected, and applied to Development with `dotnet ef database update`.
- **Build:** `dotnet build` finished with 0 warnings and 0 errors.
- **Tests:** `dotnet test` passed **69 / 69**. The run discovered 69 cases and skipped none. Each test uses an isolated, migrated SQLite database and a fixed clock of 2026-04-15 16:00 UTC in a UTC−04 zone.
- **Manual matrix:** **43 OK / 0 FAIL** against Development at http://localhost:5299.
- **Lock observation:** two sessions were observed against the same database.
- **Browser:** keyboard and viewport checks in the built-in browser.

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-003`; `FR-REG-001`–`FR-REG-005`; `BR-REG-001`–`BR-REG-004` | `Registration`, `RegistrationService`, protected Register POST, unique `(UserId, EventId)` index, `BEGIN IMMEDIATE` transaction | Service: `DraftEvent_IsUnavailable`, `SameUser_CannotRegisterTwice`, `CompetingRequests_ForLastSeat_OnlyOnePersists`, `CancelledEvent_IsUnavailable`, `ExactStart_Register_IsUnavailable`. HTTP: `Register_ValidPost_PersistsAndConfirms`, `Register_DraftPost_ExplainsUnavailability`, `Register_RequiresAuthenticationAndAntiforgery`. Manual: Event 40 at Capacity 2 → current 1 / remaining 1. Duplicate refused with 1 row. Third user refused when full with 2 rows. Draft 41, Cancelled 42 and started 43 refused with 0 rows. Simultaneous final-seat POSTs on Event 48 → 1 Success / 1 Full, 1 row | VERIFIED FOR LESSON SLICE | Final seat verified with real concurrent requests and committed rows |
| `UC-004`; `FR-REG-006`–`FR-REG-008`; `BR-REG-005`–`BR-REG-006` | Mine, owner-scoped Cancel, derived counts | `OwnCancellation_DoesNotDeleteAnotherUsersRegistration`; `ExactStart_OwnCancellation_IsRefusedAndRowRemains`. Manual: each user sees only their own rows. Foreign Registration 3 → 404, row intact. Own cancel → count 1 → 0. Started Event 45 refused. Cancelled Event 46 before its start → allowed | VERIFIED FOR LESSON SLICE | Exact-start refusal verified with the fixed clock |
| `FR-SRH-004`; `FR-SRH-008` | `EventDetailsViewModel`, persisted counts; Published/Cancelled Details retained | `Details_PublishedEvent_ProvidesCurrentAvailabilityModel`; `Details_DraftOrMissing_ReturnsEventNotFoundWith404`; manual Details counts; Cancelled 42 → 200; Draft and missing → 404 | VERIFIED FOR LESSON SLICE | Index query and 10/25/50 paging unchanged (catalog tests + manual) |
| `FR-EVT-011`; `BR-EVT-008` | Transactional Draft `DeleteConfirmed` + Registration existence check | `DraftDelete_WithRegistration_IsRefused`. Manual: a Draft with an anomalous Registration → refused, both rows kept. After removing that Registration, the same Draft was deleted | VERIFIED FOR LESSON SLICE | Ownership and Draft guard retained (Lesson 6 tests pass) |
| `FR-EVT-004`; `FR-EVT-006`; `BR-EVT-009` | Owned Edit transaction + current-count Capacity floor | `PublishedCapacity_BelowCurrentCount_IsRejected`; `RegisterAndCapacityEdit_OrderedWritesPreserveInvariant` ×2; `RegisterAndCapacityEdit_CompetingPostsPreserveInvariant`; `CapacityReductionHoldingLock_ThenRegistration_RecountsAndIsFull`. Manual: Event 40 Capacity 1 → field error "…(2)", values retained, row unchanged. Capacity 3 → accepted with owner/status kept. Simultaneous Register + Edit on Event 49 → count 2 / Capacity 2 with matching feedback | VERIFIED FOR LESSON SLICE | Inherited Edit behavior re-verified by Lesson 5–6 tests |
| `NFR-REL-001`–`NFR-REL-003`; `AC-005`; `AC-009` | SQLite persistence, FK/unique constraints, coordinated writers, controlled rejections | `RelationalConstraints_RejectInvalidRows` ×3; competing tests; lock observation | PARTIAL | Verified for Register, Edit and Delete. Lesson 9 coordinates Cancel with Event edits |
| `AC-004` | Participant Register, Mine, Cancel | Manual matrix plus keyboard browser flow (Register → View My Registrations → Cancel My Registration) | VERIFIED FOR LESSON SLICE | See the focus-visibility observation below |
| `AC-010` | Cumulative suite plus registration tests | 69 discovered / 69 executed / 69 passed / 0 skipped | PARTIAL | Administrator scope pending |
| `FR-ACC-006` | Participant/Organizer authorization retained | Previous role tests plus new ownership tests; manual: Participant → AccessDenied on Manage; anonymous Register → Login | PARTIAL | Full acceptance includes Administrator scope |

### Manual verification matrix — observed results

| Scenario | Observed result |
| --- | --- |
| Valid enrollment and availability | Event 40 (Published, 2026-12-23 10:00, Capacity 2, 0 rows) showed current 0 / remaining 2. Register by Participant 1 → 302 to Details with "Registration confirmed.", current 1 / remaining 1, and 1 row |
| Duplicate enrollment | Second POST → "You are already registered for this Event."; still 1 (User, Event) row; unique index `IX_Registrations_UserId_EventId` present |
| Full Event | Participant 2 took the last place (current 2 / remaining 0). Details showed "No places are currently available." to Participant 3, and a direct POST was refused with 2 rows kept |
| Ineligible Event | Draft 41, Cancelled 42 and started 43 (2026-12-07 09:00) → each redirected to `/Events` with "Registration is unavailable for this Event."; 0 rows. Draft Details → 404. The exact-start case was verified with the fixed clock |
| Anonymous or tokenless POST | Anonymous → 302 to `/Account/Login?ReturnUrl=…`; authenticated without token → 400; no rows |
| My Registrations scope | Participant 1 saw only Event 40, Participant 2 saw Events 40 and 44, and Participant 3 saw the empty message. Database counts matched |
| Cancel own row before start | Participant 2 cancelled Registration 3 → redirected to Mine with success; row removed; Details 44 went from current 1 / remaining 9 to 0 / 10 |
| Cancel foreign Registration ID | Participant 1 POST Cancel 3 (owned by Participant 2) → 404; row unchanged |
| Cancel after start | Event 45 was moved to a past start → refusal "A Registration can be cancelled only before the Event begins."; row kept |
| Cancelled Event before start | Event 46 Details showed the cancellation notice and no Register button. Cancelling the own Registration was allowed and removed the row |
| Draft deletion guard | Draft with an anomalous Registration inserted directly → "This Draft Event cannot be deleted while current Registrations exist."; both rows kept. After that Registration was removed, the Draft was deleted |
| Published Capacity floor | Event 40 (2 rows) Edit to Capacity 1 → 200 with "Capacity cannot be lower than the current registration count (2)."; values retained; row unchanged |
| Valid Capacity update | Capacity 3 accepted; owner `seed-organizer-001` and Published status unchanged; 2 ≤ 3 |
| Competing final seat | Event 48 (Capacity 1): two POSTs released together → Participant 1 "Registration confirmed.", Participant 2 "No places are currently available."; 1 row |
| Register versus Edit | Event 49 (Capacity 2, 1 row): simultaneous Register + Edit to Capacity 1 → count 2 / Capacity 2; Edit returned 200 with the floor error; Register was confirmed |
| Regression | Page sizes 10/25/50 → 200 and 1 → 400; search and Category retained; Cancelled Details → 200; Draft and missing → 404; anonymous Details shows "Login to Register" (`returnUrl=%2FEvents%2FDetails%2F44`); Publish and Cancel work; Participant on Manage → AccessDenied; GET Logout → 405 and POST Logout → 302 |

### Lock coordination with two sessions

The test used Event 50 (Capacity 5) in the Development database.

- **Session A:** a separate SQLite connection ran `BEGIN IMMEDIATE`, read `SELECT Id, Capacity FROM Events WHERE Id = 50` (returned `50|5`) at 21:52:12.404, held the lock for 8 s, and ran `COMMIT` at 21:52:20.450.
- **Session B:** the app's Register POST, sent at 21:52:12.499. It was still pending after 3 s, with 0 rows. It completed at 21:52:20.608, after waiting 8.11 s, with a redirect and "Registration confirmed."; 1 row.

### Browser verification

Built-in browser, signed in as the seeded Organizer (an authenticated user can register), 2026-12-08.

| Check | Observed result |
| --- | --- |
| Details 44 | Capacity 10, current 0, remaining 10; Register is a POST form with an antiforgery token; the nav shows My Registrations |
| Keyboard Register | Tab reaches **Register**; Enter → "Success: Registration confirmed.", current 1 / remaining 9, "View My Registrations" |
| Keyboard Mine/Cancel | Tab → View My Registrations (visible dark outline), Enter → Mine. Tab → View Event → **Cancel My Registration** (visible black outline), Enter → success message and the empty state |
| Focus visibility (observation) | **Register (`button-primary`)** receives `:focus-visible`, but the inherited Lesson 6 rule `outline: 3px solid currentColor` resolves to white on the white page, so the outline is not visible. `button-secondary` and `button-danger` outlines are visible. The lesson's CSS was not changed (only the Registration list layout was added) |
| Login to Register | Anonymous Details: `<a class="button-primary" href="/Account/Login?returnUrl=%2FEvents%2FDetails%2F44">Login to Register</a>` |
| 375 px viewport | Details 44 and Mine (one item): no horizontal scrolling (scrollWidth 371); actions wrap inside the card |

> **Environment notes:** SQLite has no `UPDLOCK, HOLDLOCK`. `BeginTransactionAsync()` in Microsoft.Data.Sqlite issues `BEGIN IMMEDIATE`, which takes the database write lock before the Event is read. The coordination resource is therefore the database rather than one Event row: it is coarser, but it gives the same final-seat and Capacity-floor guarantee. The unique-violation filter uses SQLite codes 19/2067 instead of SQL Server 2601/2627. The migration was generated with `--configuration Lesson07` so that the open app instances do not lock `bin\Debug`.

## Lesson 08 — Organizer Oversight and Administrator Workflows

Evidence recorded 2026-12-08 on branch `lesson-08`:

- **Preflight:** Development Categories had no case-insensitive duplicates after trimming and no names longer than 100 characters.
- **Migration:** `EnforceCategoryNameUniqueness` was generated with `dotnet ef`, inspected, and applied. `Categories.Name` is now `TEXT COLLATE NOCASE NOT NULL` with the unique index `IX_Categories_Name`. Events per Category were preserved (1=46, 2=2, 3=1), and `PRAGMA foreign_key_check` reported no violations.
- **Build:** `dotnet build` finished with 0 warnings and 0 errors.
- **Tests:** `dotnet test` passed **96 / 96**. The run discovered 96 cases and skipped none, using isolated migrated SQLite databases and the fixed UTC−04 clock.
- **Manual matrix:** **54 OK / 0 FAIL** against Development.
- **Browser:** the built-in browser was checked with the seeded Organizer and Administrator sessions.

| Requirement / Reference | Implementation / Artifact | Verification / Evidence | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-006`, `FR-REG-009`, `FR-REG-010` | `OrganizerRegistrationViewModel`, authorized Event lookup (owner OR Administrator, behind `[Authorize(Roles = Organizer)]`), read-only `Registrations.cshtml`, Manage link | `OrganizerOversight_OwnerForeignAndDualRoleScopesAreEnforced`; `RegistrationLinks_ReflectIndependentRolesAndOwnerScope`; `DualRole_SeesEveryParticipantContact_OrdinaryOrganizerStillRefused`. Manual: Event 52 (Capacity 4) showed 2 names and emails, current 2 / remaining 2, no forms, rows unchanged. Organizer B → 404 with no data. Dual-role → 200 | VERIFIED FOR LESSON SLICE | Includes the SRS exception for Organizer+Administrator |
| `FR-ADM-001`, `BR-AUT-003`, `BR-AUT-004` | `AdminController`, `AdminUsersController`, `AdminCategoriesController` with class-level `[Authorize(Roles = Administrator)]` | `AdminRoutes_RequireAdministrator` ×4. Manual: for all 4 routes, anonymous → Login, Participant and Organizer → AccessDenied, Administrator → 200 | VERIFIED FOR LESSON SLICE | Real HTTP requests with each role |
| `FR-ADM-002`, `UC-007` | `GrantOrganizer` / `RemoveOrganizer` for existing users | `OrganizerRole_GrantAndRemoveChangeMembershipOnly`. Manual: Participant 3 grant → new session Manage 200. Repeated grant or remove → controlled message. Remove → new session AccessDenied; Event 58 kept its OrganizerId; account unchanged. Unknown Id → 404 | VERIFIED FOR LESSON SLICE | Only the Organizer role changes. Observed: the session issued before the removal still reached Manage (200) until sign-in again |
| `FR-ADM-003`, `UC-008` | All-Event Admin query (all owners and statuses), 10/25/50 pages, stable `(StartDateTime, Id)` order, 400 for an invalid size | `AdminEvents_EmptyAndFirstPageBoundaries_AreExplicit` ×4 (0/1/10/11); `AdminEvents_PaginatesAcrossAllOwnersAndStatuses_WithStablePageState` (57 Events). Manual: sizes 10/25/50, size 7 → 400, page 999 → last page, Draft/Published/Cancelled from several Organizers | VERIFIED FOR LESSON SLICE | Public and Organizer query scopes unchanged |
| `FR-ADM-004`, `FR-EVT-010`, `UC-008` | `CancelEvent` POST with `TimeProvider`; owner never changed | `AdminCancel_FuturePublishedOtherOwnersEvent_RetainsOrganizerId`; `AdminCancel_MissingAntiforgeryTokenIsRejected`; `AdminCancel_RejectsInvalidStateAndTime` ×4 (including exact start). Manual: Event 53 of Organizer B went 1 → 2 with the same OrganizerId. Draft 54, Cancelled 55 and started 56 refused. No token → 400. Cancel from page 2 → redirect keeps `page=2&pageSize=25` | VERIFIED FOR LESSON SLICE | Concurrent-Edit coordination is deferred to Lesson 9, per the lesson |
| `FR-ADM-005`, `FR-ADM-006`, `BR-CAT-001` | Category forms, collation pre-check, `NOCASE` collation + unique index migration | `Categories_CaseVariantNamesConflict`; `CategoryDatabase_UniqueIndexRejectsCaseVariants` (SQLite 19/2067); `CategoryCreate_InputBoundariesAndNormalization` ×3. Manual: Technology created; "technology" rejected with the value retained; Technology → ARTS rejected; same-name Edit accepted | VERIFIED FOR LESSON SLICE | `NOCASE` folds only ASCII letters |
| `FR-ADM-007`, `BR-CAT-002` | Confirmation GET, guarded POST, Restrict FK | `CategoryDelete_ReferencedRefusedAndUnusedSucceeds`; `CategoryDeletion_EvidenceRecord_ReferencedEventUnchanged`. Manual: Academic (53 Events) GET shows the in-use alert and no button; direct POST refused, rows intact; unused Arts deleted after GET → POST | VERIFIED FOR LESSON SLICE | The FK (`ON DELETE RESTRICT`) is the final backstop |
| `FR-ACC-006`, `AC-006`, `AC-007` | Participant/Organizer protection retained; Administrator operations added | Cross-role HTTP tests above plus retained Lesson 4–7 tests; manual role-route matrix | PARTIAL | Project-wide reconciliation is pending for Lesson 9 |
| `AC-005`, `AC-009`, `AC-010` | Constraints, controlled refusals, new and retained tests | Migration output; 96 / 96 runner result; manual 54 / 54 | PARTIAL | Cumulative critical cases recorded; the final project-wide status belongs to Lesson 9 |

### Manual verification matrix — observed results

| Scenario | Observed result |
| --- | --- |
| Owned registration view | Organizer A (seed), Event 52 at Capacity 4 with 2 Registrations: names and emails visible, current 2 / remaining 2, no forms, Registration rows identical before and after. The Manage card links to `/Events/Registrations/52` |
| Forged ownership | Organizer B (`organizerb-l8-…`) → `/Events/Registrations/52` → 404 with no names or emails |
| Dual-role exception | `dualrole-l8-…` (Organizer + Administrator) → 200 with both participants; B still gets 404 |
| Role-protected routes | `/Admin`, `/Admin/Events`, `/AdminUsers`, `/AdminCategories`: anonymous 302 → Login; Participant and Organizer 302 → AccessDenied; Administrator 200 |
| Cross-owner cancellation | Event 53 of B: status 1 → 2, OrganizerId unchanged, other columns identical; redirect `/Admin/Events?page=1&pageSize=10` |
| Ineligible cancellation | Draft 54 and Cancelled 55 → "Only a Published Event can be cancelled."; started 56 → "…only before it starts."; rows unchanged. Missing Id → 404. Exact start covered with the fixed clock |
| Anti-forgery rejection | Administrator POST without token → 400; Event 57 unchanged |
| Organizer grant and removal | Covered by the `FR-ADM-002` row above, which records the new-session behavior and the stale-cookie observation |
| Category uniqueness | Covered by the `FR-ADM-005` row; SQLite shows `IX_Categories_Name` as UNIQUE and the column as `COLLATE NOCASE` |
| Category deletion | Covered by the `FR-ADM-007` row |
| Admin oversight paging | 58 Events at the time of the browser check (56 during the matrix); sizes 10/25/50 OK; 7 → 400; page 999 → last page; Event 29 cancelled from page 2 kept `page=2&pageSize=25` and its owner. Administrator-only sees no Registration links and gets AccessDenied on that route; dual-role has a link on every card and can open a foreign Event |
| Inherited regressions | Catalog 10/25/50 and size 1 → 400; Cancelled Details 200; Participant Register/Mine/Cancel; Organizer Edit/Publish/Cancel/Delete — all OK |

The development database had 56–58 Events during the run rather than exactly 57. The 57-Event case with identical starts is verified by the automated test.

### Browser verification

Built-in browser, 2026-12-08. The Organizer pages were checked with `organizer@campus.local` and the Administration pages with `admin@campus.local`.

| Check | Observed result |
| --- | --- |
| Manage links | All 52 owned cards (7 Draft, 38 Published, 7 Cancelled) start with **View Registrations** |
| Registrations page | h1, Event h2, Capacity 4 / 2 / 2, `section aria-labelledby="participant-list-heading"`, two participant cards, no forms. Tab → "Back to My Events" with a visible focus outline |
| Admin navigation | Admin nav shows **Administration** and no Organizer link |
| Keyboard paging | `/Admin/Events`: the select is labelled "Events per page"; ArrowDown + Tab + Enter → `?pageSize=25`, "Showing 1–25 of 58 Events.", "Page 1 of 3"; 19 Cancel forms; 0 Registration links (Administrator-only) |
| Focus | **Cancel Event** (`button-danger`): visible black outline. **Keep Category** link: visible blue outline. **Manage Events** and the other `button-primary` controls receive `:focus-visible`, but the inherited rule draws a white outline on the white page (same observation as Lesson 7) |
| Category form | The "Category name" label is associated with the input. Typing "technology" + Enter → "A Category with this name already exists." below the field, value retained, `input-validation-error` class. The message is not linked with `aria-describedby` |
| In-use delete | Academic: `role="alert"` "This Category is currently used by one or more Events and cannot be deleted.", no delete button; Tab → Keep Category |
| 375 px | `/Admin`, `/Admin/Events` (pages 1 and 2), `/AdminUsers`, `/AdminCategories` (Create, Edit, Delete) and `/Home/Privacy`: no horizontal scrolling; all controls labelled; every POST form carries an antiforgery token |

> **Environment notes (SQLite):**
>
> - The Category collation is `NOCASE` instead of `SQL_Latin1_General_CP1_CI_AS`. It ignores case only for ASCII letters.
> - The `HasMaxLength(100)` limit is model metadata only; SQLite `TEXT` does not enforce length, so `[StringLength(100)]` is the enforcing layer.
> - SQLite does not put the index or FK name in its errors. The handlers therefore check `19/2067` plus `Categories.Name` for uniqueness, and `19/1811` or `19/787` plus "FOREIGN KEY" for the in-use delete.
> - The migration rebuilt the `Categories` table (SQLite cannot alter a column's collation), and EF Core did this automatically.
> - The dual-role test account got Administrator through a direct SQL insert in the local environment, because the UI only manages Organizer.
