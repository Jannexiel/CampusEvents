# Lesson 05 — Guided Exercises

## Exercise 1: extend the management list with location

**Diff (`Views/Events/Manage.cshtml`)** — one new `dt`/`dd` pair in the existing `.event-meta` list, after Category:

```diff
                         <div>
                             <dt>Category</dt>
                             <dd>@eventItem.Category.Name</dd>
                         </div>
+                        <div>
+                            <dt>Location</dt>
+                            <dd>@eventItem.Location</dd>
+                        </div>
                         <div>
                             <dt>Starts</dt>
```

No controller predicate, schema, or entity change. `dotnet build` succeeds.

**Desktop vs. narrow rendering:**

- **Desktop (1280 px):** Location sits in the same two-column grid as Status, Category, Starts and Capacity — label in the 112 px column, value beside it — for every owned Event.
- **Narrow (375 px):** the media query stacks each pair; "Location" appears on its own line above its value (e.g. "Main Library, Room 204"), long values wrap, and there is no horizontal scrolling.

**Challenge:** Rendering `Location` only changes what an already-authorized response shows. Which rows reach the View is decided by the server query `Where(e => e.OrganizerId == organizer.Id)`; a View cannot hide data it was never given, nor protect data it was given. Removing a column from the View would not stop a request from reaching another owner's Event — only the server-side filter does that.

## Exercise 2: add an independent invalid-input regression

**Deliverable:** `OrganizerEventHttpTests.Create_EndEqualsStart_IsRejectedAtExactBoundary` (passes).

It submits valid fields with `EndDateTime` set to exactly the submitted `StartDateTime`, with an authenticated cookie and an antiforgery token from the Create GET, and asserts:

- HTTP 200 with "End date and time must be after the start date and time.";
- companion inputs retained (`Robotics Workshop`, `Engineering Hall`) and Category options rebuilt (`Academic`);
- Event count still 1 and the sentinel row unchanged.

**Contrast with the guided test:** the guided R3 "time" case uses an end *before* the start (09:00 vs 10:00). The new case sits on the exact boundary. Both fail because the rule is `StartDateTime >= EndDateTime` (strict "after"), so equality is rejected, matching `CK_Events_StartBeforeEnd`.

**Challenge:** Browser `required` stops an empty field from being sent from the rendered form — a usability hint. Server `[Required]` checks every request that actually arrives, including ones sent without the form or with the attribute removed. The browser hint reduces round trips; the server rule is the contract.

## Exercise 3: attempt ownership and protected-field tampering

**Deliverable:** `OrganizerEventHttpTests.Tampering_ForeignRouteIdAndForgedCreateFields_AreRejectedOrIgnored` (passes).

- Two SQL-backed Organizers (role membership asserted separately with `IsInRoleAsync`), each owning a Draft.
- Signed in as the owner, a valid-looking Edit (token from the owner's own Edit GET) is posted to the **other** Organizer's route ID → **404**.
- A Create posted with `OrganizerId = other` and `Status = Published` → **302 to `/Events/Manage`**.
- Before/after evidence: both existing Drafts byte-for-byte unchanged; 3 Events total; the new Event has `OrganizerId = signed-in Organizer` and `Status = Draft`.

**Threat-boundary diagram**

```text
Browser (untrusted)                         Server (authoritative)
-------------------                         ---------------------------------------------
POST /Events/Edit/{otherId}   ──────────►  [Antiforgery]  token valid? ── no ─► 400
  Title=Hijacked                             │ yes
                                             ▼
                                           [Role]  Organizer?  ── no ─► AccessDenied
                                             │ yes
                                             ▼
                                           [Owner + Draft query]
                                             Id == otherId && OrganizerId == me && Draft
                                             │ no match
                                             ▼
                                           404 — no assignment, no SaveChanges

POST /Events/Create           ──────────►  [Antiforgery] → [Role] → bind EventInputModel
  OrganizerId=other                          (OrganizerId/Status/CreatedAt are not properties:
  Status=Published                            they never bind)
                                             ▼
                                           server assigns OrganizerId=me, Status=Draft,
                                           CreatedAt=TimeProvider → SaveChanges → 302
```

**Challenge:** Hiding the Edit link only affects discoverability. The tampering test never uses a link: it posts directly to the route, and the owner/Draft query is what refuses it.

## Exercise 4: evaluate the form-validation design

**Decision paths**

```text
Create POST                                   Edit POST /{id}
-----------                                   ---------------
Antiforgery filter ──fail──► 400              Antiforgery filter ──fail──► 400
Role [Authorize Organizer] ─fail─► login/denied   Role [Authorize Organizer] ─fail─► login/denied
Model binding + DataAnnotations                Resolve current user
  (required, range, chronology via              Owner + Draft query by route id ──none──► 404
   IValidatableObject)                          Model binding + DataAnnotations (as Create)
Category exists (AnyAsync)                      Category exists (AnyAsync)
ModelState invalid ──► rebuild options,         ModelState invalid ──► rebuild options,
                       return View (no write)                          return View (no write)
Resolve current user (owner)                    Map editable fields onto tracked Event
Map fields + server fields                      SaveChanges ──► 302 Manage
  (OrganizerId, Draft, CreatedAt)
Add + SaveChanges ──► 302 Manage
FK / CHECK constraints guard the write          FK / CHECK constraints guard the write
```

| Concern | Enforcement boundary | Failure outcome |
| --- | --- | --- |
| Required fields | `EventInputModel` DataAnnotations | Form redisplayed with field error |
| Chronology (end after start) | `IValidatableObject.Validate`; DB `CK_Events_StartBeforeEnd` | Form error; DB rejects if bypassed |
| Category existence | Controller `ValidateCategoryAsync` (`AnyAsync`); DB foreign key | Form error; DB rejects if bypassed |
| Authenticated owner | `GetUserAsync(User)`; server assigns `OrganizerId` | `Challenge()` |
| Draft eligibility | Edit query predicate `Status == Draft` (GET and POST) | 404, no mutation |
| Foreign-key integrity | Database | Write rejected |
| Antiforgery | `[ValidateAntiForgeryToken]` + `asp-antiforgery` | 400 before the action runs |

**Trade-off:** keeping each check at its own boundary gives precise user feedback (form validation) while the database still protects stored data if another code path skips the application checks. The cost is some repetition between Create and Edit.

**Proposed safe refactoring:** extract the shared tail — `await ValidateCategoryAsync(model); if (!ModelState.IsValid) { await PopulateCategoryOptionsAsync(model); return View(model); }` — and the editable-field mapping into one private method `ApplyEditableFields(Event target, EventInputModel model)`, used by both Create (on a new `Event`) and Edit (on the tracked owned Draft). Server-owned fields (`OrganizerId`, `Status`, `CreatedAt`) stay assigned only in Create, so the allowlist does not change. Ownership and Draft lookups stay inline in each action.

**Regression checklist for that refactoring**

- R2: forged `OrganizerId`/`Status`/`CreatedAt` still ignored on Create.
- R3 + boundary test: each invalid input still redisplays with options and writes nothing.
- R4 + tampering test: foreign/Published/Cancelled still 404 on GET and POST, rows unchanged.
- R5: valid Edit changes only editable fields; invalid Edit leaves the row unchanged.
- Catalog tests: public Index/Details unchanged.

**Challenge:** A Published-Event capacity floor would need a persisted Registration relationship (Event ↔ Participant with a status such as Active/Cancelled) so the server can count active registrations at mutation time and reject a capacity below that count — ideally inside the same transaction as the update to avoid a time-of-check/time-of-use race.
