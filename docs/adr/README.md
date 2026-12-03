# Architecture decision records

Short notes on why FedTech Search is built the way it is. Each has the context, the decision and
its consequences. Add a new numbered file when a decision changes; don't rewrite history.

| # | Decision |
|---|---|
| [0001](0001-all-dotnet-backend-with-worker-host.md) | All-.NET backend with a separate worker host |
| [0002](0002-only-the-worker-runs-migrations.md) | Only the worker runs migrations |
| [0003](0003-rules-first-optional-llm.md) | Rules first, optional LLM fallback, qualifications never sent to an LLM |
| [0004](0004-verbatim-qualifications.md) | Verbatim rule for qualifications |
| [0005](0005-postgres-for-search.md) | Postgres for search, including radius search in SQL |
| [0006](0006-email-privacy.md) | Double opt-in, hashed tokens, never logging email addresses |
| [0007](0007-api-rendered-job-pages.md) | Job pages rendered by the API instead of Angular SSR |
| [0008](0008-ecs-fargate-over-eks.md) | ECS on Fargate over EKS |
| [0009](0009-terraform-over-cdk.md) | Terraform over CDK |
| [0010](0010-launch-without-llm.md) | Launch without the LLM fallback, Bedrock later |
