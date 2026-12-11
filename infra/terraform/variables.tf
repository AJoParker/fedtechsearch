variable "domain" {
  description = "Public domain. Its Route 53 hosted zone must already exist (registering in Route 53 creates it)."
  type        = string
  default     = "fedstack.dev"
}

variable "region" {
  description = "Region for everything except the CloudFront certificate (always us-east-1)."
  type        = string
  default     = "us-east-2"
}

# GitHub sends OIDC subjects in the immutable form, with owner and repository IDs, so a renamed
# or re-created repository can't take over the roles. Look it up with
#   gh api repos/<owner>/<repo>/actions/oidc/customization/sub   (sub_claim_prefix)
variable "github_sub_prefix" {
  description = "Subject prefix of the repository whose main branch may deploy's OIDC tokens (repo:owner@id/name@id)."
  type        = string
  default     = "repo:AJoParker@28148217/fedtechsearch@1470707045"
}

variable "alert_email" {
  description = "Receives CloudWatch alarms and budget alerts (confirm the SNS email once)."
  type        = string
}

variable "monthly_budget" {
  description = "Monthly AWS cost budget in USD; alerts at 80% actual and 100% forecast."
  type        = number
  default     = 100
}

variable "services_enabled" {
  description = "Run the API and worker services. False for the first apply, before CI has pushed any images."
  type        = bool
  default     = false
}

variable "image_tag" {
  description = "Image tag in the Terraform-managed task definitions. CI registers newer revisions with commit-SHA tags."
  type        = string
  default     = "bootstrap"
}
