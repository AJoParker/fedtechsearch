locals {
  name       = "fedtech"
  account_id = data.aws_caller_identity.current.account_id
  base_url   = "https://${var.domain}"
  origin_dns = "origin.${var.domain}"
}
