# Lesson 10 — Exercises

The lesson asks for four exercises, recorded below:

1. Compare deployment approaches.
2. Diagnose a blocked release.
3. Review an AI-generated (or own-branch) infrastructure change.
4. Rehearse recovery.

All live data used in Lesson 10 is fictional (one Category, one Event, one Participant test account).

## 1. Compare deployment approaches

| Path | Who provisions | Who migrates | Who deploys | Who verifies | Advantage | Limitation | Executed? |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Manual | Student operator (portal + Azure CLI in Cloud Shell) | Operator as `cemsadmin`, `dotnet ef database update --context SqlServerMigrationsDbContext` | Operator, `az webapp deploy` with the tested ZIP | Operator: smoke + live checklist | Every operation is visible and understood; nothing needs standing trust between GitHub and Azure | Repeatable only by following the SOP exactly; easy to deploy a ZIP that CI never tested | **Yes** (2026-12-11, commit `5fe0d93`, ZIP `708bf223…bbe74`) |
| Hybrid | Operator (portal/CLI) | Operator, before merging a change that needs a migration | GitHub Actions `CEMS Azure Deploy` after `CEMS CI` passes, OIDC identity scoped to the Web App | Pipeline smoke test + operator checklist | The deployed ZIP is exactly the artifact CI tested; no stored Azure password | Infrastructure and schema are still manual; a missing migration is not caught by the pipeline | **Yes** ([CEMS Azure Deploy #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48716241275), commit `c15886e`, after two diagnosed failures in run #1) |
| Automated (IaC) | Bicep + provisioning workflow, approved by the operator | Pipeline step with a separate migration identity | Pipeline | Pipeline + operator | Reproducible environments; drift becomes visible (`what-if`) | Needs bootstrap trust, cost guards and repository-specific scripts that the lesson leaves unfinished | No |
| AI agent-assisted | Agent drafts or edits IaC/workflows; human reviews | Same as the pipeline it builds | Same as the pipeline it builds | Human reviews diffs and results | Faster authoring and troubleshooting | The agent's output is only as safe as the review; the agent must not hold standing cloud authority | Codex Web: no. An AI assistant was used interactively; every Azure command was run in the student's own Cloud Shell session, and every password was typed by the student into hidden prompts |

**Typing a CLI command is not automation.** When the operator types `az webapp deploy`, a person decides when it runs, which file is uploaded and whether the tests passed. When the pipeline runs it, the trigger (merge to `main`), the input (the CI artifact with a checked SHA-256) and the precondition (`needs: ci`) are encoded and enforced the same way every time, independent of who is at the keyboard.

## 2. Diagnose a blocked release

**Failure gate evidence.** The CI quality gate was demonstrated on 2026-12-10 with a disposable branch: [CEMS CI #2](https://github.com/Jannexiel/CampusEvents/actions/runs/48677664915) on PR #2 (`ci-fallo` → `main`) had one intentional failing assertion. Result: "Failed: 1, Passed: 119, Total: 120"; the publish/package steps were skipped and no `cems-release` artifact was produced. PR #2 was closed unmerged and the branch deleted. The passing run is [CEMS CI #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48677470082) (119/119). The Lesson 10 workflow reuses the same gate (now 127 tests incl. SQL Server/LocalDB): [PR #3 run](https://github.com/Jannexiel/CampusEvents/actions/runs/48687988387) 127/127.

**Why deployment cannot start.** In `cems-deploy-azure.yml`, the `deploy` job has `needs: ci`. If any step of the `ci` job fails, GitHub marks the dependent job as skipped, so the OIDC login, the ZIP upload and the smoke test never run. In addition, the deploy job downloads the artifact `cems-release-${{ github.sha }}`; a failed CI produces no artifact, so even a manual re-run of the deploy job would have nothing to deploy.

**A real blocked release (2026-12-11).** [CEMS Azure Deploy #1](https://github.com/Jannexiel/CampusEvents/actions/runs/48714575639) passed CI but the `deploy` job failed at `azure/login` with `AADSTS700213` (no federated credential for the immutable-ID subject). Because the job stopped at login, nothing was uploaded and the live site kept the previous release. The fix was in Azure (correct the federated subject), not in the pipeline; the re-run then exposed a second blocker (Web App lookup needs listing rights), fixed in code with `resource-group-name` (PR #4) instead of widening the role. Run #2 succeeded.

**Migration failure equivalent.** The pipeline does not migrate. The equivalent dependency is procedural: the operator applies and verifies migrations (`__EFMigrationsHistory` head) **before** merging. If `dotnet ef database update` fails, the merge does not happen, so the pipeline never deploys code that expects the new schema. An automated path would express this as a `migrate` job between `ci` and `deploy` (`deploy: needs: [ci, migrate]`), run with a migration identity, never the runtime user. This was not exercised against the live database.

## 3. Review an infrastructure / workflow change

Reviewed diff: `.github/workflows/cems-deploy-azure.yml` (added on `lesson-10`) and the Azure CLI commands used for provisioning.

| Line / setting | Controls | Review |
| --- | --- | --- |
| `permissions: contents: read` (top level) and `id-token: write` only in the `deploy` job | Permissions | Correct: only the deploy job can request an OIDC token; CI and pull requests cannot reach Azure |
| `if: github.ref == 'refs/heads/main'` plus the federated subject `repo:Jannexiel/CampusEvents:ref:refs/heads/main` | Permissions | Two independent locks: a branch other than `main` cannot get a token even if the `if` were removed |
| `client-id` / `tenant-id` / `subscription-id` from secrets, no `client-secret`, no publish profile | Secrets | Correct: nothing reusable is stored in GitHub |
| Role assignment `Website Contributor` at the Web App scope | Permissions | Least privilege for ZIP deploy. **Unsafe alternative to reject:** `Contributor`/`Owner` at subscription scope, which an AI suggestion might propose "to fix an auth error" |
| `--sku F1 --is-linux false` | Cost | Correct. **Finding during this lesson:** the CLI now defaults to Linux; omitting `--is-linux false` silently created a Linux plan. Correction: always pass the OS flag and check `reserved`/`kind` after creation |
| `--use-free-limit --free-limit-exhaustion-behavior AutoPause` | Cost | Correct: at the free limit the database pauses instead of billing. **Unsafe alternative:** `BillOverUsage` |
| `concurrency: group: cems-azure-deploy, cancel-in-progress: false` | Reliability | Two merges cannot deploy at the same time, and a running deployment is not cut in half |

**Verifying without paid resources:** `az ... --query` reads (plan `reserved`, DB `useFreeLimit`, role scope) and `az deployment group what-if` for Bicep show the effect before anything is created; the workflow can be checked with a pull request (CI only, no Azure access).

## 4. Rehearse recovery

**Checklist (Azure):**

1. Identify the running release: commit `5fe0d93`, ZIP SHA-256 `708bf223d8e569444632d355ff521f4f2f9bb6263735db09400e0e941a7bbe74` (`Operations-SOP.md`). Previous release on this host: none (first deployment), so a code rollback means redeploying a retained earlier ZIP or reverting on `main`.
2. Check schema compatibility: `__EFMigrationsHistory` head `20261211004534_InitialSqlServer`. A previous ZIP is only safe if it expects the same head.
3. Backup: Azure SQL automatic backups for `cemsdb` (local redundancy). Choose a restore point before the incident.
4. Restore **to a new database name**, validate counts (Events, Registrations ≤ Capacity, users, roles, Categories, migration head), then switch `ConnectionStrings__DefaultConnection` and restart.
5. Run the SOP Verify stage and record the outcome.

**Rehearsal:** **UNEXECUTED on Azure** — creating a second database was avoided to keep the cost at zero. The executed rehearsal is the isolated SQLite restore from Lesson 9 (`Recovery-and-Incident-Response.md`).

**Why replacing the ZIP does not undo migrations.** The ZIP contains code; the schema lives in the database. Deploying an older ZIP leaves every applied migration in place, so the old code may meet columns or tables it does not expect. Undoing a schema change needs a reviewed down-migration or a database restore, both run by the migration/DBA identity.
