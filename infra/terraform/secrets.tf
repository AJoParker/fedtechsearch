# Values the app needs at runtime. ECS injects them as environment variables.
#   - USAJOBS key and email: you set them (see infra/README.md), so they never touch Terraform.
#   - Admin key and feedback salt: generated here, written write-only (not in state). Read the
#     admin key from Secrets Manager when you need /admin/feedback.

resource "aws_secretsmanager_secret" "usajobs_api_key" {
  name        = "${local.name}/usajobs-api-key"
  description = "USAJOBS API key (set with aws secretsmanager put-secret-value)"
}

resource "aws_secretsmanager_secret" "usajobs_email" {
  name        = "${local.name}/usajobs-email"
  description = "Email registered with the USAJOBS API key (sent as User-Agent)"
}

ephemeral "random_password" "admin_key" {
  length  = 48
  special = false
}

resource "aws_secretsmanager_secret" "admin_api_key" {
  name        = "${local.name}/admin-api-key"
  description = "Key for /admin/feedback"
}

resource "aws_secretsmanager_secret_version" "admin_api_key" {
  secret_id                = aws_secretsmanager_secret.admin_api_key.id
  secret_string_wo         = ephemeral.random_password.admin_key.result
  secret_string_wo_version = 1
}

ephemeral "random_password" "feedback_salt" {
  length  = 48
  special = false
}

resource "aws_secretsmanager_secret" "feedback_salt" {
  name        = "${local.name}/feedback-salt"
  description = "Secret for hashing visitor IPs in tag reports"
}

resource "aws_secretsmanager_secret_version" "feedback_salt" {
  secret_id                = aws_secretsmanager_secret.feedback_salt.id
  secret_string_wo         = ephemeral.random_password.feedback_salt.result
  secret_string_wo_version = 1
}

# Shared secret CloudFront adds to every request to the load balancer; the ALB rejects requests
# without it, so nobody can reach the API (or fake CloudFront-Viewer-Address) around CloudFront.
# It has to appear in the CloudFront config, so it is a normal (stateful) value.
resource "random_password" "origin_verify" {
  length  = 48
  special = false
}
