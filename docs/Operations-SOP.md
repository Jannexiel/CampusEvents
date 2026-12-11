# CEMS — Deployment Standard Operating Procedure (SOP)

Use this SOP for a **planned, approved change**: promoting a CEMS Release artifact and applying reviewed EF Core migrations. Use another document for other situations:

- An outage or a failed restore: [`Recovery-and-Incident-Response.md`](Recovery-and-Incident-Response.md) (runbook).
- A suspected account compromise: the playbook in that same document.

The host, its secret store and the named operators are chosen in Lesson 10. Until then, each `‹…›` field below is a required input, not an assumption.

## Stages

| Stage | Operator action | Required handoff information |
| --- | --- | --- |
| **1. Approve** | Confirm the change owner, reviewer, target environment and deployment window. Confirm that CI passed for the exact commit | Approval record; release commit; artifact SHA-256; CI run URL; test counts |
| **2. Preflight** | Confirm the target database identity (file/server and database name), the current migration head (`dotnet ef migrations list` against the target, run by the deployment identity), protected configuration present, service identity and a **recovery point taken** | Configuration inventory (`Production-Readiness.md` §1); backup reference + recovery owner; key-ring location |
| **3. Change** | (a) Stop or drain the app if the migration is not backward compatible. (b) Apply the reviewed migrations with the **deployment** identity only. (c) Deploy the approved artifact unchanged and recheck its SHA-256 on the host. (d) Start with `ASPNETCORE_ENVIRONMENT=Production`, `ConnectionStrings__DefaultConnection` and `Application__TimeZoneId` from the secret store | Ordered steps, commands, environment, change record ID |
| **4. Verify** | Smoke checks: startup log (no time-zone or connection failure); `/Events` 200; Details 200; Login/Logout; Participant Register → My Registrations → Cancel; Organizer Create → Publish; Administrator `/Admin/Events`; foreign roster → 404; a forced error shows the generic page; `__EFMigrationsHistory` head equals the expected migration | Smoke-test outcomes, schema version, sample trace IDs (no participant data) |
| **5. Respond** | If any Verify step fails: **stop**. Then choose: redeploy the previous artifact (code only), restore the database to the preflight recovery point (only for data or schema damage, by the DBA, per runbook R4), or escalate. Never drop or recreate a database that holds data. Never use `EnsureCreated` | Trigger, responsible operator, preserved logs, communication via the owner named in the approval |

**Go / no-go rule:** promote only when all of the following hold:

- CI passed.
- The SHA-256 matches.
- The runtime and migration identities are distinct.
- The secrets and the key ring are provisioned.
- A recovery point exists.
- Every `BLOCKED` control in `Production-Readiness.md` has a named owner and a decision or an approved exception.

## Commands (reference, repository root)

```powershell
# Build, test and publish the reviewed revision
dotnet build .\CampusEvents.Tests\CampusEvents.Tests.csproj -c Release
dotnet test  .\CampusEvents.Tests\CampusEvents.Tests.csproj -c Release --no-build
dotnet publish .\CampusEvents.csproj -c Release -o .\artifacts\CampusEvents-Release

# Package and fingerprint
tar -cf .\artifacts\CampusEvents-Release.tar -C .\artifacts\CampusEvents-Release .
certutil -hashfile .\artifacts\CampusEvents-Release.tar SHA256

# Migration state (run by the deployment identity against the verified target only)
dotnet ef migrations list -- --environment Production
```

**Expected migration head:** `20261209020911_EnforceCategoryNameUniqueness`. All four migrations:

1. `InitialCemsCatalog`
2. `AddIdentityAuthentication`
3. `AddParticipantRegistrations`
4. `EnforceCategoryNameUniqueness`

## Release record (Lesson 9 handoff)

| Field | Value |
| --- | --- |
| Source | Branch `lesson-09`, commit **"Lesson 09: Implemented and Verified"** (parent `1753d74` "Lesson 08: Implemented and Verified"). The artifact below was published from the working tree that this commit records, and `git status` showed no other tracked change after the commit |
| TargetFramework / SDK | `net10.0` / .NET SDK 11.0.100 (runtime 10.0.15) |
| Build configuration | Release, `dotnet publish CampusEvents.csproj -c Release -o artifacts\CampusEvents-Release` |
| Tests on that tree | 2026-12-09: `dotnet build` 0 warnings / 0 errors; `dotnet test` **119/119 passed**, 0 failed, 0 skipped |
| Artifact (tar) | `artifacts\CampusEvents-Release.tar`, SHA-256 `e1d68c8e92092bdefe86b02fb70d5a5d59219a5c00422820ff018b1a9d9e1cb4` |
| Artifact (zip, same files) | `artifacts\CampusEvents-Release.zip`, SHA-256 `DA6D9FE12572589D735E5C7D9B22BAFF7103BED08AC5ADED86D4E2AF3CC37760` |
| Published files | 48 files; no `.db`, no secrets in the published JSON |
| Migration head | `20261209020911_EnforceCategoryNameUniqueness` |
| Target / approver / smoke-test reference | **PENDING — LESSON 10** |
| CI run | **Passed** 2026-12-10: [CEMS CI #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48677470082) on PR #1 (`lesson-09` → `main`), head `59498e0`, build commit (PR merge ref) `58f65305281797d25087a31bd5ec8ebf1ad38815`. Tests **119/119 passed**. Artifact `cems-release-58f6530…` (18.7 MB). **Release ZIP SHA-256 `B0814CC445814635D7D279A70F0F827A301ED3BB980030062EB364CDB5668741`**. Use this CI digest for promotion in Lesson 10 |
| CI failure gate | 2026-12-10: [CEMS CI #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48677664915) on temporary PR #2 (`ci-fallo` → `main`) with one intentional failing test. Result **Failure**: "Failed: 1, Passed: 119, Total: 120". Publish and package steps skipped, no `cems-release` artifact, only `cems-test-results`. PR #2 closed unmerged and branch `ci-fallo` deleted |

> A `tar`/`zip` digest identifies these exact bytes. A new publish produces new file timestamps and therefore a different digest. That is why the approved digest is the one recorded for the retained archive (or for the CI artifact), not one recomputed from a fresh build.
