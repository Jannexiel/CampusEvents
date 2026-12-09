# Lesson 09 — Exercises

The lesson asks for four exercises, recorded below:

1. The foundational exercise: diagnose and repair an authorization regression.
2. "Choose a fair account-request budget", one of the two exercises selected from the added set.
3. "Preserve useful security evidence without exposing a roster", the second selected exercise.
4. The required Administrator-compromise tabletop.

All records use fictional accounts (`@example.test`, `@campus.local`) and disposable SQLite databases.

## 1. Diagnose and repair an authorization regression

**Requirements:** `BR-AUT-002`–`BR-AUT-004`, `NFR-SEC-001`, `AC-006`, `AC-009`.

**Disposable regression.** In the local working copy only, the class-level guard `[Authorize(Roles = RoleNames.Organizer)]` was removed from `EventsController.Registrations(int id)`. The `[HttpGet]` and the owner-or-Administrator Event query were left in place. The edit was made by the phase A script on 2026-12-08 and restored byte for byte afterwards ("archivo restaurado identico: True").

**Lost boundary.** The UC-006 rule is `authenticated AND Organizer AND (owner OR Administrator)`. Without the role check, the action still filters Events by owner, so a signed-in **Participant** no longer receives the role refusal (302 → `/Account/AccessDenied`). The request reaches the action and gets the ownership 404. No foreign data leaks in this variant, but the role boundary required by `BR-AUT-003`/`NFR-SEC-001` is gone. An Administrator-only account could also reach the dual-role branch. A role check and a row-ownership filter answer different questions, so one cannot stand in for the other.

**Focused regression test** (new): `AuthorizationRegression_RosterRequiresOrganizerAndOwnership_AndMutationsStayGuarded`.

| Actor | Request | Expected |
| --- | --- | --- |
| Participant (direct URL, not the menu) | `GET /Events/Registrations/{id}` | 302 → `/Account/AccessDenied` |
| Participant | Forged `POST /Events/Cancel/{id}` with a valid token | `/Account/AccessDenied` |
| Foreign Organizer | `GET /Events/Registrations/{id}` | 404 and the participant email is absent |
| Owner Organizer | `GET /Events/Registrations/{id}` | 200 with the participant listed |
| — | Event row (fresh context) | Unchanged |

**Observed (phase A log, 2026-12-08):**

| Step | Result |
| --- | --- |
| Guard removed → focused test | **Failed**: `Assert.Equal() Failure: Expected: Found, Actual: NotFound`, 1 failed / 0 passed |
| Guard restored → focused test | **Passed**, 1/1 |
| Cumulative suite after restore | 119 discovered, **119 passed**, 0 failed, 0 skipped |

**Diff.** The final repository diff for this exercise is the new test only. The temporary guard removal was never committed.

**Challenge.** Replacing the refusal with the generic 500 page would not meet SRS §11 or `NFR-SEC-005`. An authorization refusal is an *expected* outcome with its own response (AccessDenied or 404). Turning it into an unexpected-fault 500 would hide the real boundary from users and tests. It would also send a normal event into the error logs and would not restore the missing role check.

## 2. Choose a fair account-request budget

**Scenario.** Many students sign in during a campus Event from browsers behind one NAT address. An attacker elsewhere repeats login POSTs.

| Partition key | Advantage | False positive / abuse failure |
| --- | --- | --- |
| Client IP (+ path), the current lab policy | Simple. Needs no account knowledge, so it cannot reveal whether an account exists. Stops one noisy source | A campus NAT shares one budget, so legitimate students get 429. A distributed attacker using many IPs avoids it. It is only correct if forwarded headers come from a trusted proxy |
| Submitted username/email | Slows guessing against one account from many IPs | An attacker can exhaust a known student's budget, which works like a lockout attack. A different response for real and unknown accounts would reveal accounts, so the budget must apply to any submitted value |
| Authenticated user | Fair per person for signed-in actions | Not available for Login/Register, which are anonymous by definition. Suitable for costly authenticated operations instead |

**429 wording (implemented):** HTTP 429, `Retry-After: <seconds>`, plain text `Too many attempts. Please try again later.`. The message is the same whether or not the account exists. Ordinary GET navigation keeps working: after the 429, `GET /Events` returned 200.

**Usability observation (built-in browser, 2026-12-09):** the 429 body is plain text, with no layout, navigation or link back. A user must press Back. Linking the retry message to the shared layout would be a later improvement and was not changed here.

**Tested with the Lesson 9 policy (local Production host, phase B §2):**

| Request | Result |
| --- | --- |
| Permitted Login POST (valid token, fictional credentials) | 200 with the generic "Invalid login attempt." |
| Repeated Login POSTs | 200, 200, then **429** with `Retry-After: 60` |
| Register POST while the budget was exhausted | 429. A fresh query found no `AspNetUsers` row for `rejected-create@example.test` |
| Automated tests | Allowed → 429 → recovery after the short test window. A second partition (`X-Test-Remote-IP`) is unaffected. Event registration is not limited (`AccountPosts_RateLimit_AllowsThenRefuses429_ThenRecovers`, `AccountPolicy_AppliesToAccountFormsOnly_NotEventRegistration`) |

**Lab budget vs production.** The values 5 per minute per path and address only make the behavior observable in a few requests. A production budget needs the host's real client-address source (trusted proxy) and the campus peak-traffic and NAT data. It is an operator decision (`OPS-ACCOUNT`, `BLOCKED—HOST NOT SPECIFIED`). Identity lockout stays off (`lockoutOnFailure: false`). Turning it on would need thresholds, lockout tests and a non-enumerating message, and would let attackers lock out known students.

## 3. Preserve useful security evidence without exposing a roster

**Scenario.** A support ticket contains a screenshot of a foreign Event's registration list and a pasted server error that includes a connection detail.

**Replacement evidence** (from the phase B run on a disposable copy; no names or emails):

| Field | Value |
| --- | --- |
| Event ID | 53 (owned by Organizer B) |
| Actor role | Ordinary Organizer (`seed-organizer-001`, not the owner, not Administrator) |
| Request | `GET /Events/Registrations/53` |
| Status | **404**. The body contains neither participant names nor emails |
| Security event | `Security action RegistrationRosterRead by seed-organizer-001 on Event/53: DeniedNotFoundOrForeign; trace 0HNQLJQBDKV77:00000003` |
| Timestamp | 2026-12-08 ≈22:46 local (UTC−04), from the logger |
| Unexpected-error contrast | `GET /` with a temporary fault → **500**, the generic page with `Reference: <trace id>`. The exception text, `Data Source` and paths were absent from the page and appeared only in the restricted server log |
| Authorization contrast | Participant → `/Admin` → 302 to AccessDenied (the 403-equivalent in this app). Missing Details ID → 404 |

**Redacted reproduction procedure:**

1. Create two fictional Organizers and one fictional Participant.
2. Organizer B publishes an Event and the Participant registers.
3. Organizer A requests `/Events/Registrations/{B's event}`. Expect 404 and the security-event line above.
4. A user with both Organizer and Administrator gets 200, which is the allowed exception.

**Custody.** The original screenshot and the error paste contain personal data and a connection detail. They go to restricted storage under the security authority. Retention and access to them are decided by the **data/privacy owner**, and the connection credential is **rotated** by the host operator. Both roles are still unnamed (`Production-Readiness.md` §4). The ticket keeps only the redacted fields above.

## 4. Tabletop — compromised Administrator account

**Held:** 2026-12-09. The student filled every role as a classroom tabletop. The institution has not named real people for these roles.

**Scenario:**

1. Administrator account *A* grants itself Organizer.
2. *A* signs in again.
3. *A* opens the roster of an Event owned by Organizer *B*.

**Roles:**

- Facilitator / recorder
- Application operator
- Security/identity authority
- Database operator
- Data/privacy owner

**Timeline and decision log:**

| t | Observation / decision | Role | Evidence (custody) |
| --- | --- | --- | --- |
| T0 | Review finds `OrganizerGrant by A on User/A: Succeeded`, then `ForeignRegistrationRosterRead by A on Event/E: Succeeded` (both the same actor ID, trace IDs recorded) | Application operator | Two log lines exported to restricted storage (security authority) |
| T0+5 min | No approved change ticket for the grant, so treat it as suspected misuse or compromise | Security authority | Absence of approval recorded |
| T0+10 min | **Contain:** remove Organizer from *A*, disable *A*'s sign-in, update *A*'s security stamp. Note that issued cookies remain valid until the next stamp validation, and earlier role claims can persist (Lesson 8 observation). Key-ring rotation (signs everyone out) is held unless key exposure is suspected | Security authority decides; application operator executes | Action times and operator |
| T0+15 min | Check for other grants or roster reads by *A*, and role-table changes outside the app (DB operator compares `AspNetUserRoles` with the security events) | DB operator + security authority | Query results with IDs only |
| T0+30 min | Exposure: one roster for Event *E*, meaning names and emails of *n* current participants (count only in the record) | Data/privacy owner | Event ID and participant count |
| T0+30 min | Notification and retention: **decided by the privacy owner under institutional policy**. The developer does not set recipients or deadlines | Data/privacy owner | Decision reference |
| T0+60 min | Recover: credential reset for *A* through the identity authority, reinstate intended roles, then run the SOP Verify role checks: *A* gets 404 on a foreign roster when it is not Organizer, and Admin routes still work | Security authority + application operator | Verification results |
| Review | Compare the options below | All | Decision log |

**Options compared in the review:**

- **(i) Block self-grant in `GrantOrganizer`.** Cheap and stops the direct path. It fails if *A* can create or promote a second account, reset credentials, or edit roles in the database or code.
- **(ii) A second Administrator approves.** It fails if *A* can create or control that Administrator.
- **(iii) Independently governed privileged access**, for example the campus identity provider or two independent approvers that *A* cannot provision. This is effective only when *A* has no authority over the provider, the deployment or the role store.

The CEMS slice **documents** this limitation and does not implement a new privilege system, which would need its own approved requirements and tests.

**Safe containment check.** Every action above either removes privilege or preserves metadata. None deletes logs or data.

**Recovery verification action.** A fresh session for *A* requests `/Events/Registrations/E` and gets AccessDenied or 404. Removing Organizer from *A* removes the dual-role exception, and `AspNetUserRoles` matches the approved state.
