# FedTech Search: Architecture and AWS Deployment Plan

Working domain: fedstack.dev
Owner: Aaron Parker (architect). Code generated with Claude Code.
Status as of 2026-11-26: roadmap phases 0 to 6 are built and run locally in Docker Compose. The AWS deployment is written as code (`infra/`, `.github/workflows/`) and validated locally; it has not been applied to an AWS account yet. Step-by-step: [`infra/README.md`](infra/README.md).

This file describes the system as built and how it will run on AWS. The feature plan lives in `docs/roadmap.md`; commands live in `README.md`. If this file and the code disagree, the code wins and this file gets fixed.

## 1. Purpose

Most federal tech jobs on USAJOBS are titled "IT Specialist (XYZ)," and the real job is only described in the duties. FedTech Search pulls announcements from the USAJOBS API and adds filterable fields: real role, working title, tech stack, seniority, clearance, and work arrangement. Every job links to the official USAJOBS posting to apply.

It never submits applications and is not affiliated with USAJOBS or OPM.

## 2. Stack

| Part | Technology |
|---|---|
| API | .NET 10 minimal API, EF Core + Npgsql |
| Ingest and alerts | .NET 10 worker host (ingest worker + `AlertWorker`) |
| Database | PostgreSQL 17 |
| Frontend | Angular 22 (standalone, zoneless, signals) |
| Local environment | Docker Compose, nginx for the web app, MailPit for test email |
| Tests | Core tests (no database) and Data/API tests with Testcontainers + Postgres |

Everything server-side is .NET. There is no Go component.

## 3. System overview

```
USAJOBS API
    |
    v
Worker host (.NET)                 PostgreSQL 17              API (.NET)            Angular app
 - ingest + enrichment   ------->   jobs, locations,  <------  - search, stats  <---  search, job pages,
 - daily stats snapshot             stats, alerts,             - job pages (SEO)      stats, alerts
 - AlertWorker (email)              feedback                   - sitemap, robots
 - runs migrations
```

- Only the worker host runs EF Core migrations. The API waits for the schema. On AWS each deploy first runs the worker image with `--migrate` as a one-off task.
- If ingest fails, search keeps serving the last good data.

## 4. Enrichment pipeline

1. **Rules first.** A taxonomy (`taxonomy.json`) maps posting text to role, tech stack, seniority, clearance, and work arrangement. Tests cover false-positive traps.
2. **Optional LLM fallback.** When the rules are not confident, the worker can ask an LLM. It is **off by default** and turned on with `Llm__Mode=LowConfidence`. Today the only provider is a local Ollama model.
3. **Qualifications are never sent to an LLM.** The qualifications parser splits the text into who may apply, specialized experience per grade, education, competencies, notes, and SES/ST technical and executive core qualifications. Every piece must appear verbatim in the posting (`Verbatim.Contains`) or it is dropped. If the parser cannot handle a posting, the page shows the original text.
4. **Reprocessing.** Raising `AlgorithmVersion` makes the next ingest re-process every stored job.
5. **Feedback loop.** "Wrong tag?" reports feed an admin summary used to tune `taxonomy.json`.

### LLM in production

| Option | Decision |
|---|---|
| Rules only (LLM off) | **Launch with this.** No extra cost, nothing extra to run. |
| Amazon Bedrock as a second provider | **Planned follow-up.** Pay per request; cheap because it only runs for low-confidence postings and results are cached. Needs a Bedrock provider next to the Ollama one. |
| Self-hosted Ollama on EC2 | **Not doing.** A GPU instance would cost more than the rest of the project combined; CPU-only is too slow. |

Until the fallback runs in production, describe it as an optional LLM fallback, not as part of the live site.

## 5. Features (phases 0 to 6)

- **Search:** keyword and location boxes, filters dialog (`FILTER_SECTIONS` in `web/src/app/models.ts` defines every filter), URL query string as the single source of truth.
- **Freshness and who can apply:** posted within, closing within, may close early, plain-language hiring paths.
- **Radius search:** `job_locations` table, haversine filter translated to SQL, distance on cards, "Nearest" sort, remote jobs optional.
- **Feedback:** "Wrong tag?" reports with an HMAC of IP + day (never the IP), rate limits, and browser-only hidden posts (RxDB).
- **Readable duties and qualifications:** see section 4.
- **Email alerts:** double opt-in, daily (7:00 AM Eastern) or weekly digests, passwordless sign-in links, one-click unsubscribe (RFC 8058), "Delete all my data." Email addresses are never logged.
- **Stats page:** `daily_stats` snapshots after each ingest, charts in plain CSS, colorblind-safe colors.
- **Indexable job pages:** the API serves `/jobs/{id}` with meta tags and JSON-LD `JobPosting`, returns 410 for closed jobs and 404 for unknown ones, and serves `sitemap.xml` and `robots.txt`.

## 6. AWS architecture

| Need | Service |
|---|---|
| Web app | S3 + CloudFront |
| API | ECS on Fargate behind an Application Load Balancer |
| Worker host (ingest + alerts) | One small always-on Fargate task |
| Migrations | One-off Fargate task per deploy, before the API rolls out |
| Database | RDS PostgreSQL 17, smallest instance class |
| Container images | ECR (API and worker images) |
| Email | Amazon SES v2 (`Email__Provider=Ses`) |
| Secrets | Secrets Manager: USAJOBS key, admin key, feedback salt, DB credentials |
| DNS and TLS | Route 53 + ACM certificate for fedstack.dev |
| Logs and alarms | CloudWatch |

Why the worker is always-on and not on a schedule: `AlertWorker` checks every 15 minutes, so a single long-running task is simpler than several EventBridge schedules.

### CloudFront routing

- Default: S3 (Angular app).
- To the load balancer: `/api/*`, `/jobs/*`, `/sitemap.xml`, `/robots.txt`.
- SPA fallback with a **CloudFront Function**, not distribution-wide custom error pages. Error pages would turn the API's 404 and 410 into 200.
- Cache the shell and job pages for one minute only, so a redeploy never serves an `index.html` that points at deleted bundles.

### Networking and cost traps

- **Avoid a NAT Gateway.** It often costs more than the API's compute. Run Fargate tasks in public subnets with locked-down security groups, or use VPC endpoints (ECR, Secrets Manager, CloudWatch Logs, S3).
- RDS in private subnets, reachable only from the API and worker security groups.
- **Client IP:** CloudFront sends `CloudFront-Viewer-Address`; the API uses it as the client IP when the request comes from inside the VPC (`Proxy__ViewerAddressHeader`), so rate limits and the feedback HMAC see the visitor, not the edge.
- **Origin lock:** the load balancer's security group only admits CloudFront's address ranges, and its listener forwards only requests carrying a secret `X-Origin-Verify` header that CloudFront adds. Everything else gets 403, so nobody can reach the API (or fake the viewer header) around CloudFront.

### Production settings

`App__PublicBaseUrl`, `Seo__ShellUrl`, `Cors__Origins`, `Email__Provider=Ses`, `Proxy__ViewerAddressHeader=CloudFront-Viewer-Address`, `Logging__Console__FormatterName=json`, and `Llm__Mode` left off at launch. The database password arrives separately as `Database__Password` (merged into `ConnectionStrings__Jobs`), injected by ECS from Secrets Manager with the other secrets. Generated secrets use Terraform ephemeral resources and write-only attributes, so they never land in state.

## 7. Infrastructure as code

**Terraform.** It appears in far more of the job postings being targeted than CDK, so it adds the most resume value. (CDK in C# is the alternative if staying all-.NET matters more.)

All infrastructure is created by code. Nothing is clicked together in the console.

- `infra/bootstrap/`: run once by hand with local state. The S3 state bucket, the GitHub OIDC provider, and two roles: `fedtech-tf-plan` (read-only, pull requests) and `fedtech-tf-apply` (only the approved `production` environment).
- `infra/terraform/`: everything else, one file per concern (`network`, `rds`, `secrets`, `ecr`, `ecs`, `alb`, `edge`, `dns`, `ses`, `monitoring`, `iam-ci`). State in S3 with the native lock file (`use_lockfile`), no DynamoDB.
- First apply runs with `services_enabled = false` (no images yet); after the first deploy it is switched on.

## 8. CI/CD

GitHub Actions, authenticated to AWS with OIDC (no long-lived AWS keys).

- **`ci.yml` (pull requests and pushes):** `dotnet format --verify-no-changes`, `dotnet test`, `ng build`, `terraform fmt`/`validate`, and `terraform plan` on pull requests (job summary).
- **`deploy.yml` (after CI passes on main):** build and push API and worker images tagged with the commit SHA, register task definition revisions that only swap the image, run the migration task (stop on a non-zero exit), roll out both services (fail if the circuit breaker rolled back), upload the web app to S3 (hashed bundles immutable, `index.html` 60 s), invalidate `/index.html`.
- **`terraform-apply.yml`:** manual, in the `production` environment with required approval.
- Terraform owns task definition settings; CI owns which image runs (`ignore_changes` on the services' task definition). After a rollout, Deploy writes the commit SHA to the SSM parameter `/fedtech/image-tag`; Terraform builds its container definitions with that tag (and `track_latest`), so a plan after a deploy shows no task definition changes. CI's revisions copy the Terraform-managed tags.

## 9. Observability

- Structured JSON logs from the API and worker in CloudWatch (`/fedtech/api`, `/fedtech/worker`, 30 days), with no email addresses ever logged.
- Ingest metrics per run, logged as named fields ("Ingest finished: {Seen} seen, {New} new, {Changed} changed, {Unchanged} unchanged, {Closed} closed in {DurationSeconds} s") and turned into CloudWatch metrics by log metric filters (namespace `FedTechSearch`: `IngestSucceeded`, `IngestFailed`, `IngestNewJobs`, `IngestDurationSeconds`, `DigestsFailed`). No metrics SDK.
- Alarms to an SNS email topic: no successful ingest in 24 hours, ingest failed, alert digests failing, API 5xx spike, no healthy API task, low database storage.
- AWS Budget with email alerts (80% actual, 100% forecast) from day one.

## 10. Cost

Rough estimate: **$50 to $80 a month**. Check the AWS Pricing Calculator before deploying. The load balancer and RDS are the main fixed costs. A NAT Gateway would push it higher, which is why section 6 avoids it.

## 11. Deployment order

Detailed commands: [`infra/README.md`](infra/README.md).

1. **Owner tasks (start now):** register the domain in Route 53, request the USAJOBS API key. (SES domain verification records are created by Terraform; production access is requested after the first apply.)
2. **Commit Phase 6.**
3. **Terraform foundation:** VPC, security groups, RDS, ECR, Secrets Manager, budget alert.
4. **CI:** GitHub Actions with OIDC, tests, image builds to ECR.
5. **Compute:** ECS cluster, API service + load balancer, worker service, migration task.
6. **Edge:** S3 + CloudFront with the routing and CloudFront Function above, ACM certificate, Route 53 records.
7. **Email:** switch to SES, send a real test digest.
8. **Verify:** Google Rich Results Test on a remote job page and an on-site job page, alarms firing as expected.
9. **Later:** Bedrock LLM fallback.

## 12. Open items

- Terraform and the workflows are validated locally (`terraform validate`, actionlint, shellcheck) but not yet applied; there were no AWS credentials when they were written.
- SES is built but untested; it needs a verified domain and production access.
- Rich Results Test not run yet (it cannot reach localhost).
- USAJOBS publishes the same postings with its own markup, so Google may rank its copy first. The Indexing API is a possible follow-up.
- `CLAUDE.md` is in `.git/info/exclude`. Decide whether to commit it.

## 13. Decision records (docs/adr)

One short note each, in [`docs/adr`](docs/adr/README.md). These are the answers to "why did you build it this way?"

- All-.NET backend with a separate worker host
- Only the worker runs migrations
- Rules first, optional LLM fallback, and qualifications never sent to an LLM
- Verbatim rule for qualifications
- Postgres for search, including haversine radius search in SQL
- Double opt-in, hashed tokens, and never logging email addresses
- Job pages rendered by the API instead of Angular SSR
- ECS on Fargate over EKS
- Terraform over CDK
- Launching without the LLM fallback, Bedrock later