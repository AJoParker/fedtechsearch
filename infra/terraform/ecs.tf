# The API (behind the load balancer), the always-on worker (ingest every 6 hours + AlertWorker
# every 15 minutes) and the one-off migrate task (worker image, --migrate) that CI runs before each
# rollout. Terraform owns the task definitions' settings; CI registers new revisions that only
# swap the image (it copies the latest revision), so an environment change here reaches the
# services on the next deploy. After a rollout CI records the deployed tag in /fedtech/image-tag,
# and Terraform builds its container definitions with that tag, so the latest revision matches
# this config and a plan shows no task definition changes.

resource "aws_ecs_cluster" "main" {
  name = local.name
}

resource "aws_cloudwatch_log_group" "app" {
  for_each          = toset(["api", "worker"])
  name              = "/${local.name}/${each.key}"
  retention_in_days = 30
}

# ---- Roles ---------------------------------------------------------------------------------

data "aws_iam_policy_document" "ecs_tasks_trust" {
  statement {
    actions = ["sts:AssumeRole"]
    principals {
      type        = "Service"
      identifiers = ["ecs-tasks.amazonaws.com"]
    }
  }
}

# Used by ECS itself: pull images, write logs, read the secrets injected as environment variables.
resource "aws_iam_role" "execution" {
  name               = "${local.name}-ecs-execution"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_trust.json
}

resource "aws_iam_role_policy_attachment" "execution" {
  role       = aws_iam_role.execution.name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AmazonECSTaskExecutionRolePolicy"
}

resource "aws_iam_role_policy" "execution_secrets" {
  name = "read-app-secrets"
  role = aws_iam_role.execution.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect = "Allow"
      Action = ["secretsmanager:GetSecretValue"]
      Resource = [
        aws_secretsmanager_secret.db_password.arn,
        aws_secretsmanager_secret.usajobs_api_key.arn,
        aws_secretsmanager_secret.usajobs_email.arn,
        aws_secretsmanager_secret.admin_api_key.arn,
        aws_secretsmanager_secret.feedback_salt.arn,
      ]
    }]
  })
}

# Used by the app code: both the API (confirmation and sign-in emails) and the worker (digests)
# send mail through SES, only as the domain identity.
resource "aws_iam_role" "app" {
  for_each           = toset(["api", "worker"])
  name               = "${local.name}-${each.key}-task"
  assume_role_policy = data.aws_iam_policy_document.ecs_tasks_trust.json
}

resource "aws_iam_role_policy" "app_ses" {
  for_each = aws_iam_role.app
  name     = "send-email"
  role     = each.value.id
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect   = "Allow"
      Action   = ["ses:SendEmail", "ses:SendRawEmail"]
      Resource = aws_sesv2_email_identity.domain.arn
    }]
  })
}

# ---- Task definitions ----------------------------------------------------------------------

# Written by the deploy workflow; "bootstrap" until the first deploy.
resource "aws_ssm_parameter" "image_tag" {
  name           = "/${local.name}/image-tag"
  type           = "String"
  insecure_value = "bootstrap"
  lifecycle {
    ignore_changes = [insecure_value]
  }
}

locals {
  image_tag = nonsensitive(aws_ssm_parameter.image_tag.value) # a commit SHA, not a secret

  connection_string = "Host=${aws_db_instance.main.address};Port=5432;Database=fedtech;Username=fedtech;SSL Mode=Require"

  common_environment = [
    { name = "ConnectionStrings__Jobs", value = local.connection_string },
    { name = "App__PublicBaseUrl", value = local.base_url },
    { name = "Alerts__TimeZone", value = "America/New_York" },
    { name = "Email__Provider", value = "Ses" },
    { name = "Email__From", value = "FedTech Search <alerts@${var.domain}>" },
    { name = "Email__Ses__Region", value = var.region },
    { name = "Llm__Mode", value = "Off" }, # rules only at launch (ARCHITECTURE.md section 4)
    { name = "Logging__Console__FormatterName", value = "json" },
  ]

  common_secrets = [
    { name = "Database__Password", valueFrom = aws_secretsmanager_secret.db_password.arn },
    { name = "Feedback__Salt", valueFrom = aws_secretsmanager_secret.feedback_salt.arn },
  ]

  worker_secrets = concat(local.common_secrets, [
    { name = "UsaJobs__ApiKey", valueFrom = aws_secretsmanager_secret.usajobs_api_key.arn },
    { name = "UsaJobs__UserAgentEmail", valueFrom = aws_secretsmanager_secret.usajobs_email.arn },
  ])

  log_options = {
    for k, g in aws_cloudwatch_log_group.app : k => {
      logDriver = "awslogs"
      options = {
        "awslogs-group"         = g.name
        "awslogs-region"        = var.region
        "awslogs-stream-prefix" = k
      }
    }
  }
}

resource "aws_ecs_task_definition" "api" {
  family                   = "${local.name}-api"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = aws_iam_role.execution.arn
  task_role_arn            = aws_iam_role.app["api"].arn
  track_latest             = true # CI registers newer revisions; don't fight them

  runtime_platform {
    operating_system_family = "LINUX"
    cpu_architecture        = "X86_64"
  }

  container_definitions = jsonencode([{
    name           = "api"
    image          = "${aws_ecr_repository.app["api"].repository_url}:${local.image_tag}"
    essential      = true
    portMappings   = [{ containerPort = 8080, hostPort = 8080, protocol = "tcp" }]
    mountPoints    = []
    volumesFrom    = []
    systemControls = []
    environment = concat(local.common_environment, [
      { name = "Seo__ShellUrl", value = "${local.base_url}/index.html" },
      { name = "Cors__Origins__0", value = local.base_url },
      { name = "Proxy__ViewerAddressHeader", value = "CloudFront-Viewer-Address" },
    ])
    secrets = concat(local.common_secrets, [
      { name = "Admin__ApiKey", valueFrom = aws_secretsmanager_secret.admin_api_key.arn },
    ])
    logConfiguration = local.log_options["api"]
  }])
}

resource "aws_ecs_task_definition" "worker" {
  family                   = "${local.name}-worker"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = aws_iam_role.execution.arn
  task_role_arn            = aws_iam_role.app["worker"].arn
  track_latest             = true

  runtime_platform {
    operating_system_family = "LINUX"
    cpu_architecture        = "X86_64"
  }

  container_definitions = jsonencode([{
    name             = "worker"
    image            = "${aws_ecr_repository.app["worker"].repository_url}:${local.image_tag}"
    essential        = true
    environment      = local.common_environment
    secrets          = local.worker_secrets
    logConfiguration = local.log_options["worker"]
    mountPoints      = []
    volumesFrom      = []
    systemControls   = []
  }])
}

resource "aws_ecs_task_definition" "migrate" {
  family                   = "${local.name}-migrate"
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 512
  execution_role_arn       = aws_iam_role.execution.arn
  task_role_arn            = aws_iam_role.app["worker"].arn
  track_latest             = true

  runtime_platform {
    operating_system_family = "LINUX"
    cpu_architecture        = "X86_64"
  }

  container_definitions = jsonencode([{
    name             = "migrate"
    image            = "${aws_ecr_repository.app["worker"].repository_url}:${local.image_tag}"
    essential        = true
    command          = ["--migrate"]
    environment      = local.common_environment
    secrets          = local.common_secrets
    logConfiguration = local.log_options["worker"]
    mountPoints      = []
    volumesFrom      = []
    systemControls   = []
  }])
}

# ---- Services --------------------------------------------------------------------------------

resource "aws_ecs_service" "api" {
  name            = "${local.name}-api"
  cluster         = aws_ecs_cluster.main.id
  task_definition = aws_ecs_task_definition.api.arn
  desired_count   = var.services_enabled ? 1 : 0
  launch_type     = "FARGATE"

  network_configuration {
    subnets          = aws_subnet.public[*].id
    security_groups  = [aws_security_group.api.id]
    assign_public_ip = true # reaches ECR, Secrets Manager and SES without a NAT gateway
  }

  load_balancer {
    target_group_arn = aws_lb_target_group.api.arn
    container_name   = "api"
    container_port   = 8080
  }

  health_check_grace_period_seconds = 60

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  lifecycle {
    ignore_changes = [task_definition] # CI rolls out new images
  }

  depends_on = [aws_lb_listener.https]
}

resource "aws_ecs_service" "worker" {
  name            = "${local.name}-worker"
  cluster         = aws_ecs_cluster.main.id
  task_definition = aws_ecs_task_definition.worker.arn
  desired_count   = var.services_enabled ? 1 : 0
  launch_type     = "FARGATE"

  network_configuration {
    subnets          = aws_subnet.public[*].id
    security_groups  = [aws_security_group.worker.id]
    assign_public_ip = true
  }

  # Never two workers at once (one ingest and one alert loop at a time): stop, then start.
  deployment_minimum_healthy_percent = 0
  deployment_maximum_percent         = 100

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  lifecycle {
    ignore_changes = [task_definition]
  }
}
