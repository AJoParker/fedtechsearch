terraform {
  required_version = ">= 1.11" # write-only attributes and ephemeral resources

  required_providers {
    aws = {
      source  = "hashicorp/aws"
      version = "~> 6.74"
    }
    random = {
      source  = "hashicorp/random"
      version = "~> 3.9"
    }
  }

  # Bucket comes from `terraform init -backend-config=backend.hcl` (see backend.hcl.example).
  # use_lockfile keeps the lock next to the state in S3; no DynamoDB table needed.
  backend "s3" {
    key          = "fedtech/terraform.tfstate"
    region       = "us-east-2" # where infra/bootstrap created the bucket
    encrypt      = true
    use_lockfile = true
  }
}

provider "aws" {
  region = var.region
  default_tags {
    tags = { Project = "fedtech-search", ManagedBy = "terraform" }
  }
}

# CloudFront only accepts ACM certificates from us-east-1.
provider "aws" {
  alias  = "us_east_1"
  region = "us-east-1"
  default_tags {
    tags = { Project = "fedtech-search", ManagedBy = "terraform" }
  }
}

data "aws_caller_identity" "current" {}
