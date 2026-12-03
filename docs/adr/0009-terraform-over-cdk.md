# 0009: Terraform over CDK

**Status:** accepted (2026-11)

## Context
All infrastructure must be created by code. The two realistic options were Terraform and AWS CDK
in C# (matching the rest of the stack).

## Decision
Terraform, with state in S3 (native lock file, no DynamoDB), a small bootstrap stack for the state
bucket and GitHub OIDC roles, plans on pull requests, and applies only through an approved GitHub
environment.

## Consequences
- Terraform appears in far more of the job postings this project targets, so it adds the most
  resume value, and it is cloud-neutral.
- A second language (HCL) next to C#; CDK would have allowed shared constants with the app.
- Generated secrets use ephemeral resources and write-only attributes, so passwords never land in
  Terraform state.
