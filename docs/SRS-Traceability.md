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
