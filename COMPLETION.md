# Completion report

What has been built in FedTech Search so far, why, and what is left. FedTech Search pulls federal
job announcements from the USAJOBS API and adds filterable fields (real role, working title, tech
stack, seniority, clearance, work arrangement), because most federal tech jobs are titled
"IT Specialist (XYZ)" and the real job is only described in the duties.

Stack: .NET 10 (minimal API, EF Core + Npgsql, worker host), Postgres 17, Angular 22 (standalone,
zoneless, signals), Docker Compose. The plan lives in [`docs/roadmap.md`](docs/roadmap.md);
architecture and commands are in [`README.md`](README.md).

**Status (2026-11-26):** all roadmap phases (0–6) are built. Phases 0–5 are committed; Phase 6
(indexable job pages) is done but **not committed yet**. The AWS deployment
([`ARCHITECTURE.md`](ARCHITECTURE.md)) is written as code and validated locally, also uncommitted,
and has not been applied to an AWS account yet (see [What's next](#whats-next)).

---

## Timeline

| Commit | Date | What |
|---|---|---|
| `d52d4b9` | 2026-11-15 | Initial project, Phase 0 foundations, Phase 1 freshness and "who can apply", filter redesign, location keyword |
| `d26e6a8` | 2026-11-15 | Patriotic light/dark theme |
| `4255ed0` | 2026-11-15 | Phase 2: radius search |
| `f76c73a` | 2026-11-15 | Phase 3: "Wrong tag?" feedback, hide posts with RxDB |
| `3ec69e9` | 2026-11-15 | Readable duties and qualifications |
| `bc3d6e6` | 2026-11-24 | Phase 4: email alerts for saved searches |
| `654f62c` | 2026-11-26 | Phase 5: public stats page |
| *(uncommitted)* | 2026-11-26 | Phase 6: job pages Google can index |

---

## Setup and tooling

- **`CLAUDE.md`** written for the repo (commands, architecture, enrichment pipeline, rules such as
  never logging email addresses and never paraphrasing qualifications).
- **Docker:** fixed the web container's nginx error; `WEB_PORT=8081` in `.env`.
- **Git:** fixed the pre-commit hook failure; added `.gitattributes` (`* text=auto eol=lf`) so tools
  that write CRLF don't break the whitespace check.
- **GitNexus** index created for the repo (`npx gitnexus analyze`).

## Roadmap phases

### Phase 0: Foundations
- EF Core migrations replace `EnsureCreated`; a database created by the old code is baselined as
  `InitialCreate` automatically. Only the ingest worker migrates; the API waits for the schema.
- Angular router: `/`, `/jobs/:id`, `/privacy`. On the search page the URL query string is the
  single source of truth, so back/forward and shared links work.
- Testcontainers-based `FedTechSearch.Data.Tests` project (real Postgres, real DI wiring, the
  sample fixture loaded through the real ingest pipeline).

### Phase 1: Freshness and "who can apply", plus the filter redesign
- Filters for posted within (1/3/7/14 days), closing within (3/7 days), may close early, and
  plain-language hiring paths ("Open to the public", veterans, current federal employees, ...).
- **Filters dialog (detour):** every filter moved into one sectioned dialog so the page scrolls only
  through jobs. Category chips above the results open the dialog straight at their section
  (Experience → Experience section). `FILTER_SECTIONS` in `web/src/app/models.ts` is the single
  place that defines a filter (chips, dialog, summary box, URL read/write).
- Extra filters added along the way: Exclude (words, agencies, tech), role type (people manager vs
  individual contributor), promotion potential, salary and GS grade range, schedule, appointment,
  travel, department.

### Location keyword (detour)
- A separate location box in the header ("Houston, TX") next to the keyword search, matching city,
  state or US.

### Phase 2: Radius search
- Coordinates from USAJOBS are stored in a new `job_locations` table (one row per duty location,
  replaced only when a job's locations change).
- "Within 25 miles of Houston, TX" (exact city / 10 / 25 / 50 / 100 miles), distance on each card,
  and a "Nearest" sort. The haversine filter is LINQ built from `Math.*` so it runs in SQL.
- Remote jobs can be included in a city search.

### Patriotic theme (detour)
- Navy, red and white identity with light and dark themes. Dark is a deep navy background with
  whitesmoke text (softer than pure white on black). Theme follows the system setting until the
  visitor picks one; the choice is applied before first paint.

### Phase 3: "Wrong tag?" feedback
- Visitors can report a wrong role, tech, seniority, clearance or work-arrangement tag and suggest a
  taxonomy value. Reports store an HMAC of IP + day, never the IP; rate limited; same-day
  duplicates stored once.
- Admin summary at `/admin/feedback` (needs `ADMIN_API_KEY`) to tune `taxonomy.json`.
- **Hide post (detour):** after a report, "Thanks, reported. Hide this post?" Hidden posts are kept
  in the browser with **RxDB** (IndexedDB via Dexie, loaded lazily, memory fallback) and excluded
  from searches; an "Undo" toast and an "Unhide" banner on the job page.

### Readable duties and qualifications (detour)
- Qualifications are parsed into a structured, readable view: who may apply, specialized
  experience per grade (as bullets), education requirements and alternatives, standard
  competencies and notes; for SES/ST postings, the numbered technical qualifications and the
  executive core qualifications.
- **Hard rule:** every extracted item must appear verbatim in the posting (`Verbatim.Contains`);
  nothing is paraphrased or generated by the LLM. The original text is always available.
- Tuned against real network engineering, UX designer and CES postings that were parsing badly;
  verbatim fixtures in `tests/fixtures/qualifications/`.
- A single paragraph of duties is shown as its own card instead of one long bullet.
- Enrichment `AlgorithmVersion` is now 10 so stored jobs re-parse.

### Phase 4: Email alerts for saved searches
- "Email me new matches" saves the current search. **Double opt-in:** nothing is sent until the
  address confirms, and every new alert is confirmed separately.
- Digests at **7:00 AM Eastern** daily, or Mondays 7:00 AM weekly, sent by an `AlertWorker` in the
  ingest host (checks every 15 minutes); `--send-alerts` runs one pass.
- `/alerts` page with emailed sign-in links (no passwords): rename, daily/weekly, pause/resume,
  delete, and "Delete all my data".
- One-click unsubscribe in every digest (`List-Unsubscribe` + `List-Unsubscribe-Post`, RFC 8058).
- Tables `subscribers`, `saved_searches`, `auth_tokens` (SHA-256 hashes only, raw tokens are
  emailed once) and `alert_deliveries` (one row per digest window, so a restarted worker never
  sends twice).
- Privacy: sign-up and sign-in answer the same for known and unknown addresses; 5 requests per
  hour per client and 3 emails per address per day; **email addresses are never logged**, not even
  inside exception messages. Privacy page rewritten.
- Email senders: SMTP to **MailPit** locally (test inbox at http://localhost:8025, in Docker
  Compose) and **Amazon SES v2** (raw MIME so the unsubscribe headers survive), chosen by
  `Email:Provider`.

### Phase 5: Public stats page
- `/stats` (header link): open tech postings, posted in the last 7 days, remote or telework share,
  then four charts: top tech, agencies hiring the most in tech, remote and telework by role
  (stacked), and new postings this week by role. Every row links to the matching search.
- New `daily_stats` table: active, new, remote and telework counts per date, dimension and value.
  The ingest worker saves today's counts after each run (Eastern date; reruns replace the day;
  a failure never fails the ingest).
- `GET /api/stats?dimension=&days=&top=` returns totals, top values with week-over-week change, and
  daily series; output-cached for an hour.
- Trend lines and "vs last week" appear once a week of snapshots exists (history starts with the
  first ingest; USAJOBS has no past counts).
- Plain CSS bars, no chart library; bar colors checked for colorblind safety and contrast in both
  themes.
- Change from the plan: only about 1 in 450 live postings is fully remote, so "Remote share by role"
  became "Remote and telework by role".

### Phase 6: Job pages Google can index *(uncommitted)*
- Direct visits to `/jobs/{id}` (shared links, crawlers) are served by the API: nginx routes
  `/jobs/*`, `/sitemap.xml` and `/robots.txt` to it. The API fills the built Angular `index.html`
  with the job's title, meta description, canonical URL, Open Graph tags, readable job text and
  JSON-LD `JobPosting`; Angular then boots on top as usual. No Angular SSR or Node server.
- JSON-LD: official title, verbatim posting text (HTML-encoded), dates, agency, salary, employment
  type, identifier, `directApply: false`. Fully remote jobs get `TELECOMMUTE` +
  `applicantLocationRequirements` (USA) and the "100% remote" sentence Google requires.
- Closed jobs return **410** with `noindex` and no JSON-LD (the page still shows the posting with a
  "This job is closed" banner); unknown IDs return 404.
- `sitemap.xml` lists `/`, `/stats` and every active job; `robots.txt` keeps `/alerts`, `/admin`
  and `/api/` out.
- The in-app job page now sets the same tab title and description, and shows the closed banner.
- Found in testing: after a web redeploy, a cached `index.html` pointed at deleted script bundles.
  The shell and job pages are now cached for one minute only.

### AWS deployment as code *(uncommitted, not applied yet)*
Implements [`ARCHITECTURE.md`](ARCHITECTURE.md) sections 6–13 for `fedstack.dev` in `us-east-2` (the CloudFront certificate is in `us-east-1`).
- **Terraform** (`infra/`): a one-time `bootstrap/` stack (state bucket, GitHub OIDC provider,
  plan and apply roles) and the main stack: VPC without a NAT gateway, RDS Postgres 17
  (`db.t4g.micro`, private), ECR, ECS Fargate (API service behind an ALB, always-on worker,
  one-off migrate task), S3 + CloudFront with a CloudFront Function for Angular routes and
  `www` redirect, Route 53 records and one ACM certificate, SES domain identity with DKIM,
  MAIL FROM and DMARC, CloudWatch metric filters and alarms, an SNS email topic, an AWS Budget, and
  a least-privilege deploy role for GitHub Actions. Generated passwords use ephemeral resources and
  write-only attributes, so they never land in Terraform state.
- **GitHub Actions** (`.github/workflows/`): `ci.yml` (format, tests, `ng build`, Terraform
  validate, plan on pull requests), `deploy.yml` (images tagged with the commit SHA, migrations
  first and stop on failure, rollout that fails on a circuit-breaker rollback, web upload with
  immutable bundles, `index.html` invalidation), `terraform-apply.yml` (manual, approved).
- **Code changes for AWS:** `--migrate` flag on the worker; `Database:Password` merged into the
  connection string; the visitor's IP taken from `CloudFront-Viewer-Address` (only from inside the
  VPC; the ALB rejects requests without CloudFront's secret header); ingest and digest logs with
  named numeric fields for CloudWatch; `.editorconfig` so `dotnet format --verify-no-changes`
  passes in CI.
- **Decision records:** ten short ADRs in [`docs/adr`](docs/adr/README.md).
- **Runbook:** [`infra/README.md`](infra/README.md), step by step from registering the domain to
  the first deploy.

---

## Quality checks

- **Tests:** 115 Core tests (no database) and 55 Data/API tests (Testcontainers + Postgres), all
  passing. They cover rule extraction and false-positive traps, qualifications parsing,
  location and radius search, tag feedback, alert tokens/schedule/digests/unsubscribe, the API
  endpoints, stats snapshots and queries, JobPosting JSON-LD, job pages, sitemap and robots,
  the CloudFront viewer-address parsing and the database password merge.
- **Infrastructure checks:** `terraform fmt` and `terraform validate` pass for both stacks;
  the workflows pass actionlint and the deploy scripts pass shellcheck; `dotnet format
  --verify-no-changes` passes. The production JSON log format was checked against the metric
  filters, and `--migrate` exits 0 in Docker.
- **Builds:** `dotnet build` and `ng build` clean (initial bundle about 385 KB, 102 KB gzipped).
- **End to end:** each phase was checked in the Docker stack with headless Chrome screenshots
  (light, dark and phone width), MailPit for emails, and log greps confirming no email address is
  logged.

## Open items

- **Commit Phase 6 and the AWS deployment code.**
- **Nothing has been applied to AWS yet** (no AWS credentials when it was written), so
  `terraform plan/apply` and the workflows have not run against a real account.
- **SES** is built but untested; it needs a verified domain and SES production access.
- **Google Rich Results Test** not run yet (it can't reach localhost): paste the source of a remote
  job and an on-site job page into it or into validator.schema.org.
- **USAJOBS publishes the same postings** with its own markup, so Google may prefer its copy. The
  Indexing API is a possible follow-up.
- `CLAUDE.md` is listed in `.git/info/exclude`, so its updates aren't committed.

## What's next

Deploy to AWS by following [`infra/README.md`](infra/README.md):

1. Register `fedstack.dev` in Route 53 and get the USAJOBS API key.
2. Run the bootstrap stack, then the first `terraform apply` with the services off.
3. Put the USAJOBS key and email in Secrets Manager; add the GitHub variables, the `ALERT_EMAIL`
   secret and the `production` environment.
4. First deploy (merge to `main`), then turn the services on with the Terraform apply workflow.
5. Confirm the SNS email, request SES production access, and run the Rich Results Test on live
   job pages.
6. Later: the Amazon Bedrock LLM fallback (ADR 0010).

Rough cost: around $50–80 a month (estimate; check the AWS pricing calculator).
