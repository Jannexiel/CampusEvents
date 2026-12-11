# CEMS — Recovery Runbook and Security Incident Playbook

Two procedures live in this document:

- The **runbook** handles a known operational symptom (HTTP 500, lost database connection, migration mismatch, unavailable catalog).
- The **playbook** coordinates decisions when an account compromise or a roster disclosure is suspected.

Planned releases use [`Operations-SOP.md`](Operations-SOP.md).

**Owners.** The institution or instructor names the following people before Lesson 10:

- application operator
- DBA/backup operator
- security/identity authority
- data/privacy owner
- escalation contact

Until then each role is written as `‹role›`. The developer does not invent notification recipients, deadlines or retention periods.

**RPO / RTO.** Not approved: `BLOCKED—POLICY UNDECIDED`, owner `‹data/privacy owner›` with `‹DBA›`. Losing recent `Registrations` rows changes capacity and what participants expect, so the RPO should be chosen with peak registration periods in mind.

---

## Part A — Outage and restore runbook

Start with **non-destructive** checks, using the minimum privilege needed. Treat every database copy as sensitive data.

| Step | Check | How (local SQLite equivalent shown; adapt to the host) | Escalate to |
| --- | --- | --- | --- |
| R0 | Is the symptom real and current? | Browser/HTTP: `/Events` status. The generic error page shows a **Reference** (trace ID). Record it | Application operator |
| R1 | Which artifact is running? | Host deployment record vs the `Operations-SOP.md` release record (SHA-256) | Application operator |
| R2 | Application/error logs | Search the restricted log for the trace ID. HTTP metadata entries (`HttpLoggingMiddleware`) show method, path, status and duration. The exception is only in the server log, never on the page | Application operator |
| R3 | Database reachable and the correct one? | Connection target from the secret store (do not print the secret). Local: file exists, `PRAGMA integrity_check` = `ok`. Startup errors: missing `DefaultConnection` or `Application:TimeZoneId` stops the app at startup by design | DBA |
| R4 | Schema matches the artifact? | `SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId`. The expected head is in the SOP. A mismatch means **stop**: do not run migrations with the runtime identity | Deployment operator |
| R5 | Restore needed? | Only for lost or corrupted data or a failed destructive migration. A code rollback does **not** bring back rows | DBA + data owner approval |
| R6 | Isolated restore | Restore the chosen backup to a **separate** database (never over the live one first). Run the R7 checks, then decide on the switch-over | DBA |
| R7 | Validate the restored copy | Counts and spot checks: `Events` (sample IDs), current `Registrations` (no count above `Capacity`), `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`, `Categories` (FK intact), `__EFMigrationsHistory` head. Local: `PRAGMA foreign_key_check` empty | DBA + application operator |
| R8 | Return to service | Point the app at the validated database through the secret store, restart, then run SOP stage 4 (Verify) | Application operator |

### Symptoms

**HTTP 500 for every page.** Check R2 for a startup or connection error, then R3.

The local outage rehearsal used a missing database directory. The result was:

- a 500 response with the generic page and a Reference;
- no path and no `SqliteException` text in the browser.

**Catalog empty but no error.** This is not an outage. The check is:

1. Count `Status = 1` (Published) Events with a future `StartDateTime`, in the **application time zone**.
2. Check `Application:TimeZoneId` against the approved policy.

**After a deployment.** Compare R1 and R4 first. A migration mismatch is a deployment failure: follow SOP stage 5.

### Restore rehearsal record (isolated, 2026-12-08)

| Item | Value |
| --- | --- |
| Operator | J. Victoria (acting as DBA/operator; student environment) |
| Source database | Development `CampusEvents.db` (SQLite, local Windows host) |
| Backup point | 2026-12-08T22:46:43 local, `VACUUM INTO` → `%TEMP%\cems-l9-backup.db` |
| Restore target | Separate copy `%TEMP%\cems-l9-restore.db` (never over the source) |
| Counts at the backup point | Events 58, Registrations 9, AspNetUsers 16, AspNetRoles 2, AspNetUserRoles 6, Categories 4, `__EFMigrationsHistory` 4 |
| Counts read back from the restore | Identical |
| Integrity | `PRAGMA integrity_check` = ok. `PRAGMA foreign_key_check` empty |
| Migrations | `20261205215804_InitialCemsCatalog`, `20261205234953_AddIdentityAuthentication`, `20261209014628_AddParticipantRegistrations`, `20261209020911_EnforceCategoryNameUniqueness` |
| Application check | Production build pointed at the restored copy on `http://localhost:5295`: `/Events` 200 and the Details of the newest Published Event 200 |
| Result | **Restorable and consistent** at that recovery point |
| Open items | Backup encryption and key custody, the host's backup feature, an RPO/RTO approval, and the restore permission model on the Lesson 10 host |

---

## Part B — Security incident playbook: Administrator self-grant followed by a foreign roster read

**Trigger.** In the restricted security-event log, the same actor ID appears in this sequence:

1. `OrganizerGrant by <actor> on User/<actor>: Succeeded`, a self-grant.
2. After a new sign-in, `ForeignRegistrationRosterRead by <actor> on Event/<id>: Succeeded`.

This is allowed by the current rules: an Organizer+Administrator may read a foreign roster. The risk is that the same person controlled how they obtained the second role. CEMS does **not** have independent role governance (see `Production-Readiness.md` §2).

| Phase | Action | Who decides / acts | Evidence kept (no roster contents) |
| --- | --- | --- | --- |
| 1. Detect | An alert or review finds the event pair. Confirm both entries and their trace IDs | Application operator | The two security-event lines (actor ID, action, target ID, outcome, UTC time, trace ID) |
| 2. Triage | Was the grant approved through an out-of-band request? Is the account owner reachable through a known channel? | Security/identity authority | Approval record or its absence |
| 3. Contain | Remove the Organizer role (`/AdminUsers`, or directly by the identity authority if the Admin account itself is suspect). Disable sign-in for the account. **Invalidate sessions**: update the user's security stamp. Existing cookies are rejected at the next security-stamp validation, which runs on Identity's default interval, not immediately. Cookies issued before a role change keep their old claims until then (Lesson 8 observation). If key compromise is suspected, rotate the Data Protection key ring, which signs out everyone | Security authority (approves); application operator (executes); host operator (key ring) | Time of each action and the operator |
| 4. Preserve | Export the relevant log window to restricted storage. Do not export the roster page or screenshots of participant data | Application operator → security authority (custody) | Log export hash and location |
| 5. Investigate | Other grants by the same actor, other foreign roster reads, sign-in failures and 429 bursts around that time, any role-table change made outside the app | Security authority | Findings list |
| 6. Escalate disclosure | Which Event roster (names and emails of its participants) may have been seen. **Notification decisions belong to the privacy owner under institutional policy**; the developer does not decide recipients or deadlines | Data/privacy owner | Event ID and participant **count** only |
| 7. Recover | Restore intended roles. Credential reset for the affected account through the identity authority. Verify with the SOP stage 4 role checks | Security authority + application operator | Verification results |
| 8. Review | Lessons learned: whether to require independent approval for Organizer grants to Administrators, block self-grant, or move role governance outside the app. Each needs its own approved requirement | All roles | Decision log |

**Self-grant prohibition vs independent governance.** Blocking self-grant in `GrantOrganizer` stops the direct path. It does not stop an Administrator who can create or promote a second account they control, reset its credentials, or change the role tables or the deployed code. Independent governance helps only if the requester cannot control the approvers, the policy or the role store. This lesson **documents** the limitation; it does not implement a new privilege system.

The tabletop record for this scenario is in [`Lesson09-Exercises.md`](Lesson09-Exercises.md).

---

## Part C — Lesson 10 host specifics (Azure)

| Step | Azure equivalent |
| --- | --- |
| R0–R2 | `https://cems-jannexiel.azurewebsites.net/Events`; App Service logs (`az webapp log download` or Log stream). Never paste connection strings or cookies into tickets |
| R1 | Deployed artifact: the latest `CEMS Azure Deploy` run summary ("Deployed commit") and `Operations-SOP.md` release records (current: `c15886e`, CI ZIP `C4EDE189…341C9E`; previous manual: `5fe0d93`, `708bf223…bbe74`) |
| R3 | Check the `ConnectionStrings__DefaultConnection` setting **exists** (do not print it); SQL firewall rules for the **current** Web App outbound IPs; free-offer database may be **auto-paused** after the monthly free limit (expected, not an outage of the code) |
| R4 | `SELECT MigrationId FROM __EFMigrationsHistory` as `cemsadmin`; expected `20261211004534_InitialSqlServer` |
| R5–R7 | Azure SQL point-in-time restore **to a new database name** in the same server, validate, then switch the connection string. Never restore over `cemsdb` first |
| Code rollback | Redeploy the previous ZIP with `az webapp deploy` (the previous CI artifact can be downloaded from its run), or revert on `main` so the pipeline redeploys. **Replacing the ZIP does not undo a migration**: schema changes stay until a reviewed down-migration or a database restore |

**Rehearsal status (Lesson 10):** an Azure point-in-time restore was **not executed** (no second database was created, to keep cost at zero). The isolated SQLite restore rehearsal from Lesson 9 remains the executed evidence. Status: **UNEXECUTED on Azure**.
