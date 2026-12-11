# CEMS — Deployment Standard Operating Procedure (SOP)

Use this SOP for a **planned, approved change**: promoting a CEMS Release artifact and applying reviewed EF Core migrations. Use another document for other situations:

- An outage or a failed restore: [`Recovery-and-Incident-Response.md`](Recovery-and-Incident-Response.md) (runbook).
- A suspected account compromise: the playbook in that same document.

The host, its secret store and the operator were chosen in Lesson 10: Azure App Service + Azure SQL (see "Lesson 10 — Azure procedure" below and `Production-Readiness.md` §10). Fields still written `‹…›` are institutional decisions that remain open.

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

## Lesson 10 — Azure procedure (as executed)

Host, owner and identities are now known (see `Production-Readiness.md` §10). The commands below are the ones actually run, with secrets entered at hidden prompts and never typed into a command line or a file in Git.

**Migrations (operator, `cemsadmin`, from a host allowed by a temporary single-IP firewall rule):**

```bash
export ConnectionStrings__DefaultConnection="<admin connection, hidden prompt>"
dotnet ef database update --context SqlServerMigrationsDbContext   # second run must be a no-op
unset ConnectionStrings__DefaultConnection
```

Expected SQL Server migration head: `20261211004534_InitialSqlServer`. The SQLite history (`InitialCemsCatalog` … `EnforceCategoryNameUniqueness`) stays the Development/test schema. Never run migrations with `cems_runtime` and never from the web app at startup.

**Runtime user (operator, `cemsadmin`):** contained user `cems_runtime` with `db_datareader` + `db_datawriter` only; verify `CREATE TABLE` is refused (Msg 262).

**Production Administrator (operator, once per environment, idempotent):**

```bash
export ASPNETCORE_ENVIRONMENT=Production Database__Provider=SqlServer Application__TimeZoneId="SA Western Standard Time"
export ConnectionStrings__DefaultConnection="<runtime connection>" Bootstrap__AdminEmail="<email>" Bootstrap__AdminPassword="<hidden prompt>"
dotnet run --project CampusEvents.csproj --no-launch-profile -- bootstrap-admin   # exit 0; repeat → exit 0
unset ConnectionStrings__DefaultConnection Bootstrap__AdminEmail Bootstrap__AdminPassword
```

**Manual deployment (operator):**

```bash
dotnet publish CampusEvents.csproj -c Release -o ~/publish
(cd ~/publish && zip -qr ~/cems-release.zip .)
sha256sum ~/cems-release.zip
az webapp deploy -g rg-cems-jannexiel -n cems-jannexiel --src-path ~/cems-release.zip --type zip
```

**Hybrid deployment (pipeline):** merging to `main` runs `CEMS Azure Deploy`: the reusable `cems-ci.yml` job (restore, Release build, 127 tests incl. SQL Server/LocalDB, publish, ZIP + SHA-256) → only on success the `deploy` job (verify checksum, OIDC `azure/login@v3`, `azure/webapps-deploy@v3`, HTTPS smoke test on `/Events`). Pull-request CI has no Azure credentials. The pipeline deploys files only; migrations stay an operator step done **before** merging a change that needs them.

## Release record (Lesson 10, manual deployment)

| Field | Value |
| --- | --- |
| Date | 2026-12-11 03:20 UTC (2026-12-10 23:20 America/La_Paz) |
| Source | Branch `lesson-10`, commit `5fe0d93298e2677fc667079658e1cc6101cd1b94` |
| Build | Azure Cloud Shell, .NET SDK 10.0.405, `dotnet publish -c Release` |
| Artifact | `cems-release.zip`, SHA-256 `708bf223d8e569444632d355ff521f4f2f9bb6263735db09400e0e941a7bbe74` |
| CI for this code | [PR #3 CEMS CI](https://github.com/Jannexiel/CampusEvents/actions/runs/48687988387): 127 passed / 0 skipped (CI ZIP `B6B29847…E11FA4`, built from the PR merge ref) |
| Target | Web App `cems-jannexiel` (Windows F1, Brazil South), database `cemsdb` (free offer, France Central) |
| Migration head on target | `20261211004534_InitialSqlServer` |
| Operator / approver | J. Victoria (student operator); budget approval: student, instructor fallback not used |
| Smoke / acceptance | `/Events`, `/`, `/Account/Login` 200 right after deploy; full live checklist in `Project1-Traceability.md` (Lesson 10 section) |
| Hybrid run | Superseded by the pipeline release below |

> The Cloud Shell ZIP and the CI ZIP have different digests because they are separate builds (different timestamps and build hosts). The deployed digest is the Cloud Shell one recorded above.

## Release record (Lesson 10, hybrid pipeline deployment — current)

| Field | Value |
| --- | --- |
| Date | 2026-12-11 ~04:57 UTC |
| Source | `main`, commit `c15886eadcd4f0f126015587fe43be0cd3a95aee` (PR #4 on top of PR #3 `3a4f49a`, both squash-merged after CI passed) |
| Pipeline | [CEMS Azure Deploy #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48716241275): `ci / build-test-publish` 4m14s (127/127) → `Deploy tested Release ZIP` 1m39s → **Success** |
| Artifact | `cems-release-c15886e…`; Release ZIP SHA-256 `C4EDE189BB78027A0C2FF978AFC6461EF7349405FB660D217EA38A675F341C9E` (checksum re-verified in the deploy job) |
| Smoke | HTTPS `/Events` responded; summary "Live deployed URL: https://cems-jannexiel.azurewebsites.net", "Deployed commit: c15886e…" |
| Schema | Unchanged (`20261211004534_InitialSqlServer`); no migration needed for this release |
| Post-deploy check | Existing Event, Category, Registration and Administrator session intact |
| Failed attempts (kept as evidence) | [Run #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48714575639): OIDC subject mismatch (immutable-ID subject) → federated credential corrected; re-run: action could not resolve the Web App without listing rights → `resource-group-name` added (PR #4). In both failures the deploy step never uploaded anything, so the live release stayed on the manual build |
