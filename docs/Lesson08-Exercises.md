# Lesson 08 — Exercises

## 1. Current Registration counts in Administrator Event oversight

- **View model:** the new `AdminEventRowViewModel` has `Id`, `Title`, `OrganizerDisplayName`, `CategoryName`, `Status`, `Location`, `StartDateTime` and `CurrentRegistrationCount`. `AdminEventsViewModel.Events` is now a list of these rows.
- **Query (`AdminController.Events`):** the existing `OrderBy(StartDateTime).ThenBy(Id).Skip/Take` is followed by a `Select` that projects `CurrentRegistrationCount = item.Registrations.Count()`. EF translates this into one SQL statement with a correlated `COUNT(*)`. There is no per-Event query (N+1) and no unloaded navigation collection. `[Authorize(Roles = Administrator)]` is unchanged.
- **Razor:** each card shows `<dt>Current registrations</dt><dd>…</dd>`.
- **Why the count belongs in the read projection:** the count is derived from the authoritative Registration rows. Storing it on `Event` would need every Register and Cancel writer to keep it in sync. The projection reads the current value once per page, and commands still recount under their own transaction.
- **Verification:**
  - Test `AdminEvents_ShowCurrentRegistrationCount_AndStayAdministratorOnly` (Passed): the card shows 2 and a fresh context counts 2; an empty Event shows 0; a Participant gets AccessDenied.
  - Manual: the card for Event 52 showed 2, and the database also had 2.

## 2. Dual-role exception and ordinary ownership denial

Test `DualRole_SeesEveryParticipantContact_OrdinaryOrganizerStillRefused` (Passed):

| Assertion | Requirement |
| --- | --- |
| Ordinary Organizer (not owner) → 404 with neither email nor "Second Participant" in the body | `BR-AUT-002` ownership scope; no disclosure on refusal |
| After Administrator is added and the user signs in again: 200 | `UC-006` dual-role exception |
| Capacity 30, current 2, remaining 28 | `FR-REG-010` derived count and remaining capacity |
| Both display names and both emails, in `CreatedAt` order | `FR-REG-009` current participants and their contact data |

Separate cookie clients are used for each session.

## 3. Category input boundaries and normalization

Test `CategoryCreate_InputBoundariesAndNormalization` ×3 (all Passed). Each case uses an authenticated Administrator, a real antiforgery token and a fresh context.

| Input | Expected | Observed |
| --- | --- | --- |
| `"   "` (whitespace only) | 200 with "The Category name field is required."; no row | As expected; Categories = [Academic] |
| 101 × `a` | 200 with "The field Category name must be a string with a maximum length of 100."; no row | As expected; Categories = [Academic] |
| `"  Robotics Club  "` | Redirect; stored as `Robotics Club` | As expected; 2 rows: Academic and Robotics Club |

`[Required]`, `[StringLength(100)]` and `Trim()` are each exercised separately.

## 4. Deletion does not damage referenced Events

Test `CategoryDeletion_EvidenceRecord_ReferencedEventUnchanged` (Passed), plus the manual run:

| Request | HTTP / feedback | Database |
| --- | --- | --- |
| GET `/AdminCategories/Delete/{referenced}` | 200; "currently used by one or more Events"; no delete button | Category present; Event fields identical (snapshot) |
| POST `DeleteConfirmed/{referenced}` (valid token) | 302 → `/AdminCategories`; "This Category is in use and cannot be deleted." | Category present; Event identical |
| GET `Delete/{unused}` → POST `DeleteConfirmed/{unused}` | 302 → `/AdminCategories` | Unused Category gone; referenced Category and Event identical |
| Manual: Academic (Id 1, 53 Events) GET then direct POST | Alert, no button; refusal message | Category 1 present; still 53 Events with `CategoryId = 1` |
| Manual: Arts (unused) GET then POST | Button shown; "Arts was deleted." | Row removed |

A GET never deletes. The controller pre-check produces the friendly message. The `ON DELETE RESTRICT` foreign key is the backstop, verified in Lesson 7 as SQLite 19/1811.

## 5. Evidence boundaries for one role-restricted command: `POST /Admin/CancelEvent/{id}`

```text
Browser form (Cancel Event button, token, page/pageSize)
   │                                                    ◄── [M] manual browser: visible control, focus, feedback
   ▼
Kestrel / routing ──► Authentication (cookie) ──► Authorization [Authorize(Roles=Administrator)]
   │                                                    ◄── [H] authenticated HTTP: Login / AccessDenied / 200
   ▼
Antiforgery filter [ValidateAntiForgeryToken]           ◄── [H] missing token → 400
   ▼
Model binding (id, page, pageSize)                      ◄── [H] page state kept in the redirect
   ▼
AdminController.CancelEvent: load Event → status check → TimeProvider check → set Cancelled
   │                                                    ◄── [C] direct controller call could reach only this box
   ▼
EF Core SaveChanges ──► SQLite (Events row)             ◄── [R] relational read in a fresh context: status, OrganizerId
   ▼
302 → /Admin/Events?page=…&pageSize=… ──► TempData message rendered
                                                        ◄── [H] follow-up GET shows the role="alert"/status text; [M] readable
```

**What each kind of evidence supports:**

- **[C] Direct controller invocation** (not used here): it would show only the branch logic for a given Event state and clock. It says nothing about authorization, antiforgery or routing.
- **[R] Relational:**
  - `AdminCancel_*` tests read a fresh context. They prove that the status changes only for Published/future Events and that `OrganizerId` never changes.
  - `CategoryDatabase_*` proves the database itself rejects duplicates.
- **[H] Authenticated HTTP:**
  - `AdminRoutes_RequireAdministrator` covers the role gate.
  - `AdminCancel_MissingAntiforgeryTokenIsRejected` covers the antiforgery filter, before the action runs.
  - `AdminCancel_RejectsInvalidStateAndTime` covers controlled refusal and rendered feedback.
  - `…WithStablePageState` covers page-state binding and the redirect.
- **[M] Manual browser:** the control is reachable and labelled, focus is visible (with the `button-primary` exception noted), and the feedback is readable at 375 px.
- **Not covered:**
  - Concurrency between Admin cancellation and Organizer Edit (deferred to Lesson 9).
  - Immediate role revocation in already-issued cookies. This was observed: the old session kept access until sign-in again.
