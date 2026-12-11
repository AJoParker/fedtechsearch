# fedstack.dev deployment: where things stand

*As of December 11, 2026. Last change: commit `4ae25ec` on GitHub `main`.*

## Context
Roadmap phases 0–6 are built and committed. The AWS deployment (Terraform + GitHub Actions, per `ARCHITECTURE.md`) is written and the infrastructure is created. **The site is not live yet:** `https://fedstack.dev` returns 403 because the first deploy failed before uploading anything. It failed because AWS rejected GitHub's login, which blocks all three CI roles. Fixing that is the next step.

## Done
| Step | Status | Notes |
|---|---|---|
| Domain | ✅ | `fedstack.dev` registered in Route 53; DNS delegated |
| Bootstrap (`infra/bootstrap`) | ✅ | In **us-east-2**: state bucket `fedstack-tfstate-996918499367`, GitHub OIDC provider, `fedtech-tf-plan` and `fedtech-tf-apply` roles |
| Region change | ✅ | The organization SCP blocks us-east-1, so everything moved to us-east-2. The only exception is the CloudFront certificate, which has to be in us-east-1. The load balancer has its own us-east-2 certificate |
| Main stack (`infra/terraform`) | ✅ | 101 resources. RDS Postgres 17, ECS cluster with the API and worker at **0 tasks**, ALB, S3 + CloudFront (`E2PRPMNX356JO`), ECR, SES, secrets, alarms, $50 budget, deploy role |
| USAJOBS secrets | ✅ | Both set in Secrets Manager; checked non-empty |
| SES domain | ✅ | Domain verified, DKIM and MAIL FROM `mail.fedstack.dev` all `SUCCESS` |
| GitHub settings | ✅ | 11 repository variables, `ALERT_EMAIL` secret, `production` environment with you as the reviewer |
| Commit and push | ✅ | `4ae25ec aws-deployment-terraform-setup` |
| CI | ✅ | Passed |
| **Deploy** | ❌ | Failed at the AWS login step (below) |

## Current blocker: GitHub's OIDC token doesn't match the role trust policies
- The repository uses GitHub's **immutable subject** format, which includes the owner and repository IDs. Confirmed from CloudTrail and from `gh api .../actions/oidc/customization/sub`:
  - GitHub sends: `repo:AJoParker@28148217/fedtechsearch@1470707045:ref:refs/heads/main`
  - The roles expect: `repo:AJoParker/fedtechsearch:ref:refs/heads/main`
- All three roles have the same mismatch: deploy (`:ref:refs/heads/main`), plan (`:pull_request`), apply (`:environment:production`).

**Fix** (steps 1, 2 and 5 are done in the code, and `fmt`/`validate` pass; steps 3 and 4 are yours): keep the immutable format (it still works after a rename, and nobody can take over the repository name), and change the trust policies to match it.
1. `infra/bootstrap/main.tf` and `infra/terraform/variables.tf`: add a variable `github_sub_prefix`, default `repo:AJoParker@28148217/fedtechsearch@1470707045`, with a comment on how to look it up (`gh api repos/<owner>/<repo>/actions/oidc/customization/sub`).
2. Use `"${var.github_sub_prefix}:pull_request"` and `":environment:production"` in the bootstrap trust documents, and `":ref:refs/heads/main"` in `infra/terraform/iam-ci.tf`.
3. Run `terraform fmt` and `validate` on both stacks. Then **you** run `aws login`, then `terraform apply` in `infra/bootstrap` (2 roles change) and in `infra/terraform` (1 role changes). This has to be local, because the apply workflow uses one of the broken roles.
4. Commit, push, and re-run Deploy (`gh run rerun 47179183281`, or the push starts a new run).
5. Update `infra/README.md` with a note about the immutable subject.

## Still to do after Deploy passes
1. **Deploy:** images pushed to ECR, migrations run on RDS, Angular app uploaded to S3. The site loads, but search fails until step 2.
2. **Turn the services on:** `gh variable set SERVICES_ENABLED -b true`, set `services_enabled = true` in `terraform.tfvars`, then run the Terraform apply workflow and approve it. The API and worker start, and the first USAJOBS ingest runs.
3. **Checks:** search, `/stats`, a job page, `/sitemap.xml`, `/admin/feedback`. The `fedtech-no-ingest-24h` alarm goes to OK.
4. **Email:**
   - Confirm the SNS subscription in Outlook, if you haven't.
   - Request SES production access (`aws sesv2 put-account-details --region us-east-2 ...`; still in the sandbox).
5. **SEO:** run the Rich Results Test on a remote and an on-site job, then submit the sitemap in Google Search Console.

## Known risks
- **Cost:** about $65–75 a month against a $50 budget, so expect budget alert emails.
- **SCP:** anything new outside us-east-2 (except the global services already created) will be denied.

## Verification for the OIDC fix
- `aws iam get-role --role-name fedtech-ci-deploy` shows the `@28148217/...@1470707045` subject (and the same for the plan and apply roles).
- The Deploy run gets past "Configure AWS credentials". `aws s3 ls s3://fedstack-web-996918499367/` lists `index.html`, and `https://fedstack.dev` returns 200.
- A test pull request shows a `terraform plan` in the CI job summary (plan role).
