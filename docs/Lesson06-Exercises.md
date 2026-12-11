# Lesson 06 — Guided Exercises

## 1. Transition matrix from evidence

Every command first loads the Event with `Id == id && OrganizerId == currentOrganizer.Id`; a miss returns 404 before any state check. "now" is `TimeProvider.GetLocalNow().DateTime`.

| Starting status | Publish | Cancel | Delete (`DeleteConfirmed`) | Edit |
| --- | --- | --- | --- | --- |
| Draft | Allowed if `StartDateTime > now` → Published. If `<= now`: refused, row unchanged | Refused ("Only a Published Event can be cancelled.") | Allowed → row removed. **Registration dependency:** must also have zero current Registrations (`BR-EVT-008`) | Allowed (validated fields only; status/owner kept) |
| Published | Refused ("Only a Draft Event can be published.") | Allowed if `StartDateTime > now` → Cancelled. If `<= now`: refused | Refused ("Only a Draft Event can be permanently deleted."); Delete GET → 404 | Allowed (validated fields only). **Registration dependency:** Capacity ≥ current Registrations (`BR-EVT-009–010`) |
| Cancelled | Refused (terminal) | Refused (terminal) | Refused; Delete GET → 404 | Refused ("A Cancelled Event can no longer be edited.") |
| Any status, foreign owner | 404 | 404 | 404 | 404 |

**Refusal rationale**

- *Ownership:* the Event is not in the Organizer's scope, so the server answers as if it does not exist (404) and never reveals or changes it.
- *State:* each command has one legal origin state; anything else would skip or reverse the lifecycle (Cancelled is terminal).
- *Time:* publishing or cancelling an Event that has already started would mislead Participants; equality counts as started (`<=`).
- *Registration-dependent:* deletion and capacity reductions need the current Registration count, which does not exist yet; these rows stay `PARTIAL`.

**Comparison with direct POSTs:** permitted — Publish on Id 9 moved status 0 → 1, with all other columns identical in the snapshot. Rejected — Publish on Id 35 (start in the past) returned the time-guard message and the snapshot was unchanged.

## 2. Boundary-time rule

`Publish_StartBoundaryAroundFixedNow` (in `OrganizerEventHttpTests`) runs three separately discovered cases with the fixed clock: start −1 s, exactly now, and +1 s. `EndDateTime` is start + 2 h, so the Event stays valid.

| Case | Expected | Result |
| --- | --- | --- |
| −1 s | Refused; status Draft | Passed |
| 0 s (equal) | Refused; status Draft | Passed |
| +1 s | Published | Passed |

Optional challenge: `Cancel_StartBoundaryAroundFixedNow` repeats this for Cancel. The −1 s and 0 s cases stay Published, and +1 s becomes Cancelled. All three cases passed. Both commands share the same strict `<= now` refusal guard; only the origin state differs (Draft vs Published).

## 3. Forged ownership across lifecycle commands

`ForgedOwnership_AcrossLifecycleCommands_IsRefused`: Organizer B signs in and gets a genuine antiforgery token. B then targets Organizer A's eligible Events: Publish on A's Draft, Cancel on A's Published, DeleteConfirmed on A's Draft, and an Edit POST with forged `OrganizerId`/`Status` fields. Passed.

| Request (as B) | Result | A's row |
| --- | --- | --- |
| POST /Events/Publish/{A draft} | 404 | unchanged (Draft) |
| POST /Events/Cancel/{A published} | 404 | unchanged (Published) |
| POST /Events/DeleteConfirmed/{A draft} | 404 | still present |
| POST /Events/Edit/{A draft} with forged owner/status | 404 | unchanged |

The manual run with `organizer-b-l6@campus.local` against the seeded Organizer's Events gave the same four 404s, and the snapshots were unchanged. A valid token proves the request came from this site; only the owner-scoped query authorizes the Event.

## 4. Expected failures and feedback

**Before:** `/Events/Edit/9` (Cancelled) redirected to Manage. The notice was `<p class="error-message" role="alert">A Cancelled Event can no longer be edited.</p>`. Success notices carry a visible "Success:" label, but errors had no label, so the outcome type depended on colour alone.

The delete warning was reviewed with keyboard only. The h1 reads "Delete Draft Event", followed by "…cannot be undone here." Tab reaches "Permanently Delete Draft" and then "Keep Event", both with a visible 3 px outline. No change was needed there.

**Change:** in `Views/Events/Manage.cshtml`, the error message is now `<strong>Not completed:</strong> @errorMessage`.

**After:** the same request shows "Not completed: A Cancelled Event can no longer be edited.", announced through `role="alert"`. The outcome is now clear without colour, and it matches the "Success:" pattern. The controller, authorization and business checks were not touched. Tests still pass 49/49 and Event Id 9 is unchanged (Cancelled).

## 5. Data-dependent invariants

**Registration association:** a `Registration` row with `Id`, `EventId` (FK → Event), `ParticipantId` (FK → ApplicationUser), `Status` (Active / Cancelled) and `CreatedAt`. It carries a unique index on (`EventId`, `ParticipantId`). One Event has many Registrations. A *current* Registration is `Status == Active`.

**Invariant A (`BR-EVT-008`):** a Draft is deletable only if `COUNT(Registrations WHERE EventId = id AND Status = Active) = 0`.

- Valid: delete a Draft with 0 active Registrations.
- Rejected: delete a Draft with 1 active Registration. The row is kept, with the message "has current Registrations".

**Invariant B (`BR-EVT-009–010`):** for a Published Event with N active Registrations, `Capacity >= N`.

- Valid: Capacity 40 → 30 with N = 25.
- Rejected: Capacity 40 → 20 with N = 25. A validation error is shown and the row is unchanged.

**Consistency boundary:** the count read and the Event write (Delete or Capacity update) must run in one transaction. A new Registration insert must likewise check Capacity and insert in one transaction. Use serializable isolation, or lock the Event row (with SQLite a write transaction `BEGIN IMMEDIATE`; with SQL Server `UPDLOCK`). This stops a concurrent registration from slipping in between the check and the save. The rows that decide acceptance or refusal are the Event row (Status, Capacity) and its active Registration rows.
