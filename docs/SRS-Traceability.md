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
