# Project 1 — CEMS traceability and acceptance evidence

**Acceptance baseline:** approved SRS v1.4.0, including CR-005, `AC-001`–`AC-013`.

**Inherited records:** Lessons 5–8 are kept unchanged, with their original dates and environments, in [`SRS-Traceability.md`](SRS-Traceability.md). This file adds the final Lesson 9 reconciliation.

**Operational controls:** they are recorded separately in [`Production-Readiness.md`](Production-Readiness.md).

## Requirement status legend

- PLANNED: requirement-related implementation is scheduled.
- DEFERRED: requirement-related work has an explicit approved deferral.
- PARTIAL: only part of the required scope is complete or supported by observed results.
- IMPLEMENTED—UNVERIFIED: implementation exists; the relevant observed check is outstanding.
- VERIFIED FOR LESSON SLICE: a bounded behavior has been observed successfully.
- FAILED: an executed check did not meet its expected result.

Place pending procedures in the verification/evidence field and enter their observed results after execution.

## Evidence context

| Field | Value |
| --- | --- |
| Dates | 2026-12-08 (phase A: tools, build, tests, publish; phase B: Production-local checks, restore, performance) and 2026-12-09 (phase C: Development regression; browser checks) |
| Environment | Local Windows 10.0.26300 host. .NET SDK 11.0.100, runtime 10.0.15, `net10.0`. EF Core/Identity 10.0.15. SQLite |
| Databases | Development `CampusEvents.db` (seeded). Disposable `VACUUM INTO` copies in `%TEMP%` for the Production-mode, fault, restore and performance runs. Tests use one GUID-named migrated SQLite file per test |
| Clock | Tests: fixed 2026-04-15 16:00 UTC, application zone UTC−04, and a different host zone in the time-zone tests. Manual runs: system clock, with the Development fallback to the machine zone; `Application__TimeZoneId=UTC` for the Production-mode runs |
| Procedures | `lesson09-a/-b/-c` PowerShell runners using `HttpClient` with real anti-forgery tokens, a SQLite query tool for before/after rows, and the built-in browser. The runners and raw logs are local working files and are not committed |
| Commit | Branch `lesson-09`, commit "Lesson 09: Implemented and Verified" (parent `1753d74`) |

**Platform adaptation.** The lesson text names SQL Server/LocalDB, `src/Cems`, `tests/Cems.Tests` and `net11.0`. This repository uses three equivalents:

- **SQLite.** `BEGIN IMMEDIATE` replaces `UPDLOCK, HOLDLOCK` as the coordination lock. It is database-wide, which is coarser but gives the same ordering guarantee.
- **Paths.** The project sits at the repository root; tests are in `CampusEvents.Tests/`.
- **Target.** `net10.0`.

SQL Server-only items (principals, `sa`, `db_owner`) are recorded as host-dependent.

## Automated test record (`AC-010`)

| Command | Result (2026-12-08) |
| --- | --- |
| `dotnet build` | Build succeeded, **0 warnings, 0 errors** |
| `dotnet test CampusEvents.Tests\CampusEvents.Tests.csproj --list-tests` | **119** discovered cases |
| `dotnet test CampusEvents.Tests\CampusEvents.Tests.csproj` | **119 executed, 119 passed, 0 failed, 0 skipped** ("Test Run Successful") |
| GitHub Actions (windows-2025, 2026-12-10) | [CEMS CI #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48677470082): **119 passed, 0 failed, 0 skipped**. Failure-gate run [CEMS CI #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48677664915): 1 failed / 119 passed, job failed, no Release artifact |
| Commit-time rerun | 2026-12-09 (phase D, before the commit): build 0 warnings / 0 errors; **119 passed, 0 failed, 0 skipped** (55 s) |

Lesson 8 ended with 96 cases. Lesson 9 adds 23 discovered cases:

- 1 regression exercise
- 2 rate-limit cases
- 1 unexpected-fault case
- 1 HTTP-logging case
- 1 security-event case
- 1 + 3 + 1 time-zone cases, plus 2 startup cases
- 10 cross-workflow lock-order cases

That is 96 + 23 = 119.

### Lesson inventory vs. this repository's inherited tests

The lesson lists the reference solution's inherited tests. This repository's own Lessons 1–8 used partly different names. Each lesson row maps to the test or tests here that cover the same behavior. **Discovered cases** count each `[InlineData]` theory case.

| Lesson inventory entry | This repository (discovered cases) | Note |
| --- | --- | --- |
| `Index_Pagination_UsesAllowedSizesAndStablePageBoundaries` (3) | Same name (3) | — |
| `Index_PageNumber_NormalizesAgainstFilteredMatches` (4) | Not present as a test | Covered by the manual matrix (page 0 → 1, page 999 → last page, with search+Category+25, phase C §3). Automated coverage of page normalization is a gap |
| `Index_NoPublicMatches_NormalizesPageAndReturnsEmptyState` (1) | Not present | Manual: the no-match search shows the message, no page links and the retained criterion (phase C §3). Gap |
| `Index_HandlesMalformedQueryThroughHttp` (3) | `Index_UnsupportedPageSize_ReturnsBadRequestViewAnd400` (3) | Invalid page sizes → 400 |
| `Anonymous_ParticipantRequest_RedirectsToLoginWithLocalReturnUrl` | `Register_RequiresAuthenticationAndAntiforgery`, `LifecyclePosts_RequireRoleAndAntiforgery` (4) | Login challenge with a local return URL. Manual `/Participant` → `ReturnUrl=%2FParticipant` |
| `AuthenticatedParticipant_RoleProtectedProbe_IsDenied` | `AdminRoutes_RequireAdministrator` (4), `AuthorizationRegression_…` (1) | Participant → AccessDenied |
| `SameUser_CannotRegisterTwice`, `DraftEvent_IsUnavailable`, `CancelledEvent_IsUnavailable` | Same names (1 each), plus `ExactStart_Register_IsUnavailable` | — |
| `CompetingRequests_ForLastSeat_OnlyOnePersists` | Same name (1), plus `CapacityReductionHoldingLock_ThenRegistration_RecountsAndIsFull` | — |
| `RegisterAndCapacityEdit_CompetingPostsPreserveInvariant` (1), `…OrderedWritesPreserveInvariant` (2) | Same (1 + 2) | — |
| `OrganizerOversight_OwnerForeignAndDualRoleScopesAreEnforced` | Same (1) | — |
| `RegistrationLinks_ReflectIndependentRolesAndOwnerScope` | Same (1) | — |
| `AdminEvents_EmptyAndFirstPageBoundaries_AreExplicit` (4) | Same (4) | — |
| `AdminEvents_PaginatesAcrossAllOwnersAndStatuses_WithStablePageState` | Same (1) | — |
| `SeedAsync_IsIdempotentWithEmptyAndPartialDevelopmentData` (3) | Not present | Seeding idempotence was observed across repeated Development starts in Lessons 2–8 (`SRS-Traceability.md`), without an automated test. Gap |
| `AdminRoutes_RequireAdministrator` (4) | Same (4) | — |
| `AdminCancel_FuturePublishedOtherOwnersEvent_RetainsOrganizerId` | Same (1) | — |
| `AdminCancel_MissingAntiforgeryTokenIsRejected` | Same (1) | — |
| `OrganizerRole_GrantAndRemoveChangeMembershipOnly` | Same (1) | — |
| `CategoryDatabase_UniqueIndexRejectsCaseVariants`, `CategoryDelete_ReferencedRefusedAndUnusedSucceeds` | Same (1 each) | — |

## Lesson 9 cross-workflow concurrency evidence

**Test:** `CrossWorkflow_LockOrder_SecondWriterSeesFirstCommittedState`, 10 cases, all passed.

**Setup:**

- One isolated migrated SQLite file per case.
- Fixed clock.
- A separate holder `ApplicationDbContext` takes `BEGIN IMMEDIATE`, the same lock `EventWriteLock` runs under.

**Sequence in each case:**

1. The holder applies the first writer's effect.
2. The real command (HTTP request through the test host) starts. A `DbTransactionInterceptor` gate confirms that the command reached its `BeginTransaction`.
3. The test asserts that the command has **not completed after 300 ms**, meaning it is blocked on the lock.
4. The holder commits.
5. The command's response and a fresh third-context read are asserted.

**Bound:** every case uses a timeout and rolls back in `finally`. These are selected interleavings, not proof for every schedule.

| Pair | Holder first → command | Observed outcome |
| --- | --- | --- |
| Edit start / Publish | Edit moves the start into the past, then Publish | Publish refused; Event stays Draft |
| | Publish first, then Edit | Edit sees Published and applies only the Published rules |
| Edit start / Organizer Cancel | Edit → Cancel | Cancel refused (started); stays Published, same owner |
| | Cancel → Edit | Edit refused for the Cancelled Event; row unchanged |
| Edit start / Admin CancelEvent | Edit → Admin Cancel | Refused (started); page state kept in the redirect |
| | Admin Cancel → Edit | Edit refused; `OrganizerId` retained |
| Edit start / Registration Cancel | Edit → Participant Cancel | Refused (Event started); Registration row still present |
| | Participant Cancel → Edit | Row removed; Edit sees the new count |
| Register / lifecycle cancel | Register → Organizer Cancel | One Registration, then Cancelled |
| | Cancel → Register | Register refused; 0 rows |

## Requirement and acceptance records (Lesson 9, final reconciliation)

| Requirement / Reference | Implementation / Artifact | Verification / Evidence (observed) | Status | Notes |
| --- | --- | --- | --- | --- |
| `UC-001`, `FR-SRH-001`–`FR-SRH-009`, `AC-001` | `EventsController.Index`/`Details`, `EventSearchViewModel`, Index/Details Razor | Tests: Index ×3 pagination, search+Category, chronological order, 400 ×3, Details 404/availability. Phase C (Development, 36 public Events): catalog total equals the DB count of Published future Events; search `L6` + Category 1 + size 25, page 999 → last page with criteria retained; page 0 → 1; no-match message without page links; size 7 → 400; Cancelled Details 200 with notice; Draft 404. Browser keyboard paging: see "Browser and accessibility" | VERIFIED FOR LESSON SLICE | Deployed browse is Lesson 10 |
| `UC-002`, `FR-ACC-001`–`FR-ACC-007`, `AC-002` | `AccountController` (+ rate limiting), Identity, cookie | Tests: auth challenges, roles. Phase C: anonymous `/Participant` → Login with `ReturnUrl=%2FParticipant`; login returns to `/Participant`; after Logout the route asks for Login again; cookie `httponly; samesite=lax`. Generic "Invalid login attempt." | VERIFIED FOR LESSON SLICE | `Secure` cookie on the HTTPS host: Lesson 10 |
| `UC-005`, `FR-EVT-001`–`FR-EVT-011`, `BR-EVT-001`–`BR-EVT-010`, `AC-003` | Event forms; owner-scoped lifecycle, now locked in transactions (`EventWriteLock`) | Lifecycle tests (Lessons 5–6) + 10 cross-workflow cases. Phase C: invalid form → 200 with message, values retained, no row; foreign Edit/roster → 404 | VERIFIED FOR LESSON SLICE | — |
| `UC-003`, `UC-004`, `FR-REG-001`–`FR-REG-008`, `AC-004` | `RegistrationService`, `RegistrationsController` (Cancel now locked) | Service/HTTP tests. Phase C, capacity-1 Event: register confirmed; duplicate refused; second participant "No places"; exactly 1 row; own cancel → not listed, count 0; the freed seat is taken again | VERIFIED FOR LESSON SLICE | — |
| `BR-REG-002`–`BR-REG-004`, `BR-EVT-009`, `BR-CAT-001`–`BR-CAT-002`, `AC-005` | Unique `(UserId, EventId)`, FKs, Category `NOCASE` unique index, transactions | `RelationalConstraints_RejectInvalidRows` ×3, Category tests, final-seat tests. Lesson 7 two-session lock observation retained (`SRS-Traceability.md`). Phase C: `technology` refused; in-use Category not deleted | VERIFIED FOR LESSON SLICE | — |
| `UC-006`, `FR-REG-009`, `FR-REG-010`, `AC-006` | Roster action with an Organizer role and owner OR Administrator query, plus security events | Oversight, links and dual-role tests; regression exercise. Phase C: Organizer A → B's roster 404; B → 200 | VERIFIED FOR LESSON SLICE | Self-grant limitation documented (see `Production-Readiness.md` §2) |
| `UC-007`, `UC-008`, `FR-ADM-001`–`FR-ADM-007`, `AC-007` | Admin controllers; `CancelEvent` locked and logged; grant/remove logged | Admin tests. Phase C: Admin cancels B's Event (status 2, same `OrganizerId`); Participant `/Admin` → AccessDenied | VERIFIED FOR LESSON SLICE | — |
| `NFR-REL-001`, `AC-008` | EF Core persistence, migrations | Phase C: after an app restart the earlier Participant cookie still opens My Registrations and the Registration persists. Restore rehearsal: counts equal at the recovery point | VERIFIED FOR LESSON SLICE | Deployed persistence: Lesson 10 |
| SRS §11, `NFR-SEC-005`, `AC-009` | `UseExceptionHandler("/Home/Error")`, `Error()` → 500 + `no-store`, Lesson 9 `Error.cshtml` | Test `UnexpectedFault_NonDevelopment_…`. Phase B, Production local with a temporary `HomeController.Index` throw: `/` → **500** with "Something went wrong", "Return to Events" and Reference; no exception text, `Data Source`, path or stack; `Cache-Control: no-store, no-cache`. Direct `/Home/Error` → 500. Normal 200/404/302 unchanged. Source restored and rebuilt. DB outage → 500 generic. Missing token with a signed-in user → 400; anonymous Logout POST → 302 to Login | VERIFIED FOR LESSON SLICE | The first anonymous tokenless check expected 400 and was recorded as FAILED. Logout requires authentication, which runs before anti-forgery, so the 302 is correct. Repeated with a signed-in user → 400 (phase C §2b) |
| `AC-010` | `CampusEvents.Tests/` | 119 discovered / 119 passed / 0 skipped (see above) | VERIFIED FOR LESSON SLICE | Includes capacity, eligibility and authorization-sensitive cases |
| `NFR-SEC-001` | Role and owner guards | Route and role tests; regression exercise; Phase C direct URLs | VERIFIED FOR LESSON SLICE | — |
| `NFR-SEC-002` | Identity password hashing and policy | Configuration review (length 8, upper, lower, digit); passwords never logged (HTTP log and security events checked) | VERIFIED FOR LESSON SLICE | — |
| `NFR-SEC-003` | `[ValidateAntiForgeryToken]` on every POST; form tag helpers | Missing-token tests (Admin, lifecycle ×4, Register). Phase C: tokenless Publish → 400. Browser Lesson 8: every POST form carries a token | VERIFIED FOR LESSON SLICE | — |
| `NFR-SEC-004` | User secrets; no tracked credentials | `git ls-files` review; publish-output secret scan: none | PARTIAL | Host secret store: Lesson 10 |
| `NFR-PER-001` | Catalog/Details routes | 500 Events / 2,000 Registrations (477 Published future) on an isolated copy, single user, local host, `HttpClient` + `Stopwatch`, Production environment. `/Events`: cold start 1,044 ms, then 10 runs with median 6.3 ms and max 68.3 ms. Filtered `/Events?search=Perf&categoryId=1&pageSize=50&page=2`: median 6.1 ms, max 16.4 ms. `/Events/Details/62`: median 3.6 ms, max 8 ms | VERIFIED FOR LESSON SLICE | Well under about 2 s locally. The approved deployed environment is Lesson 10 |
| `NFR-PER-002` | `IQueryable` filter → `CountAsync` → `OrderBy(Start).ThenBy(Id)` → `Skip/Take` → projection | Code review in this lesson. EF command log of the Development app (phase C, 2026-12-09) for `GET /Events` shows two SQL statements: `SELECT COUNT(*) FROM "Events" WHERE Status = 1 AND StartDateTime > @now`, then a page query `… ORDER BY StartDateTime, Id LIMIT @p2 OFFSET @p` in a subquery joined to `Categories`. Only the selected page is fetched. The Admin list uses the same pattern with a `COUNT` subquery (Lesson 8) | VERIFIED FOR LESSON SLICE | No materialization before paging; no N+1 |
| `NFR-USA-001`–`NFR-USA-004` | Role navigation, form feedback, confirmation pages, status messages | Lessons 5–8 browser records. Lesson 9: 429 response observed (plain text, no navigation) | PARTIAL | Usability observation: the 429 page has no link back |
| `NFR-ACC-001`–`NFR-ACC-003` | Labels, headings, keyboard, paging state | Browser checks (Lessons 5–8 and Lesson 9 keyboard paging) | PARTIAL | Known: `button-primary` focus outline is white on white (recorded since Lesson 7, unchanged) |
| `NFR-REL-002`, `NFR-REL-003` | Transactions, constraints, locked writers | Refusals leave rows unchanged (tests and phase C); capacity never exceeded | VERIFIED FOR LESSON SLICE | — |
| `NFR-COM-001`, `NFR-COM-002` | Razor + project CSS | Installed browsers: Edge 158.0.4370.61, Chrome 158.0.8127.108. Built-in browser (Chromium) at desktop and 375 px widths in Lessons 5–9 | PARTIAL | See "Browser and accessibility" |
| `AC-011` | All NFR families above | Combined status | PARTIAL | Open: focus outline; deployed checks |
| `AC-012` | Release artifact; `.github/workflows/cems-ci.yml` | Local Release publish + SHA-256 (`Operations-SOP.md`). GitHub Actions 2026-12-10: [CEMS CI #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48677470082) passed on PR #1 (119/119; Release ZIP SHA-256 `B0814CC4…8741`). Failure gate: [CEMS CI #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48677664915) failed with 1 intentional failing test (120 total), and no Release artifact was produced | PARTIAL | Live URL, migration, startup and smoke: **NOT EXECUTED**, Lesson 10 |
| `AC-013` | Root `README.md` | Rewritten with the actual layout, SDK, TargetFramework, EF tool, user secrets, migrations, tests, Release, CI and doc links. Commands match the ones executed in this lesson | VERIFIED FOR LESSON SLICE | — |

## Browser and accessibility (Lesson 9)

Built-in browser (Chromium 156.0.8078.129 in the Claude desktop app), 2026-12-09, Development app on `http://localhost:5299`, anonymous Visitor.

| Check | Observed result |
| --- | --- |
| Filtered paging by keyboard | `/Events?search=Hall&categoryId=1&pageSize=25`: "Showing 1–25 of 34 events.", "Page 1 of 2", `nav aria-label="Event results pages"` with Next and Last. Focus was placed on the last result link; Tab → Tab reached **Last** (`:focus-visible`, solid blue ≈2.7 px outline, visible). Enter → `page=2`: "Showing 26–34 of 34 events.", "Page 2 of 2", First/Previous only. Search "Hall", Category "Academic" and 25 per page all retained |
| Labels | Search ("Search title or location"), Category and "Events per page" labels are associated with their controls (`for` = `search`, `categoryId`, `pageSize`). Single `h1` "Upcoming Campus Events" |
| 429 as a user sees it | Five fictional Login POSTs → 200 each; sixth → 429 `Retry-After: 60`. Submitting the Login form with the keyboard while exhausted shows only the plain text "Too many attempts. Please try again later." (status 429), with no layout, heading or links. Browser Back returns to the Login page; ordinary navigation still works. **Usability observation**, not changed in this lesson |
| 375 px | Filtered catalog page 2 and Login: `scrollWidth` 375 = viewport, so no horizontal scrolling. Viewport reset to desktop afterwards |
| Inherited observation | `button-primary` `:focus-visible` outline uses `currentColor` (white) on a white page, so it is not visible. Recorded since Lesson 7; the lessons do not ask for a CSS change |
| Second desktop browser | Edge 158.0.4370.61 and Chrome 158.0.8127.108 are installed (versions read from the executables). They were **not** driven interactively in this lesson, because this environment can only operate the built-in browser. `NFR-COM-001` therefore stays PARTIAL until a second browser is exercised by hand |

**Harness note (phase B, 2026-12-08).** The first Development regression run failed 20 checks with empty responses. The application had started correctly ("Now listening on: http://localhost:5299"). The cause was in the PowerShell runner: variable names are case-insensitive, so `$base` (a date) overwrote `$script:Base` (the URL) and `$P1` (a client) overwrote `$p1` (an account). Every request then failed with "An invalid request URI was provided". The runner was corrected, those failures are superseded by the phase C run (2026-12-09): **28 OK / 0 FAIL**. They are recorded here rather than deleted.

## Operational controls

See `Production-Readiness.md` §8 (`OPS-ACCOUNT`, `OPS-HTTP-LOG`, `OPS-PRIV`, `OPS-SECRETS`, `OPS-DATA`, `OPS-SUPPLY`, `OPS-RECOVERY`). Host-dependent controls are pending or blocked for Lesson 10 and are not marked VERIFIED from local evidence.
