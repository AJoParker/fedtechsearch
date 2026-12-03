# Copy these into the GitHub repository variables (see infra/README.md).

output "deploy_role_arn" {
  value = aws_iam_role.deploy.arn
}

output "ecr_api_repository" {
  value = aws_ecr_repository.app["api"].repository_url
}

output "ecr_worker_repository" {
  value = aws_ecr_repository.app["worker"].repository_url
}

output "ecs_cluster" {
  value = aws_ecs_cluster.main.name
}

output "ecs_services" {
  value = { api = aws_ecs_service.api.name, worker = aws_ecs_service.worker.name }
}

output "task_definition_families" {
  value = {
    api     = aws_ecs_task_definition.api.family
    worker  = aws_ecs_task_definition.worker.family
    migrate = aws_ecs_task_definition.migrate.family
  }
}

output "migrate_network" {
  description = "Subnets and security group for running the migrate task."
  value = {
    subnets         = join(",", aws_subnet.public[*].id)
    security_groups = aws_security_group.worker.id
  }
}

output "web_bucket" {
  value = aws_s3_bucket.web.bucket
}

output "cloudfront_distribution_id" {
  value = aws_cloudfront_distribution.main.id
}

output "site_url" {
  value = local.base_url
}

output "name_servers" {
  value = data.aws_route53_zone.main.name_servers
}
