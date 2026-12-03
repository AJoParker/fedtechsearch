# Alarms from ARCHITECTURE.md section 9. The worker logs JSON in production
# (Logging__Console__FormatterName=json), so metric filters read the named fields of
# "Ingest finished: {Seen} seen, {New} new, ..." and "Alert digests: ... {Failed} failed".

resource "aws_sns_topic" "alerts" {
  name = "${local.name}-alerts"
}

resource "aws_sns_topic_subscription" "email" {
  topic_arn = aws_sns_topic.alerts.arn
  protocol  = "email"
  endpoint  = var.alert_email # confirm the subscription email once
}

locals {
  metric_namespace = "FedTechSearch"
  worker_logs      = aws_cloudwatch_log_group.app["worker"].name
}

resource "aws_cloudwatch_log_metric_filter" "ingest_succeeded" {
  name           = "ingest-succeeded"
  log_group_name = local.worker_logs
  pattern        = "{ $.State.What = \"Ingest finished\" }"
  metric_transformation {
    name      = "IngestSucceeded"
    namespace = local.metric_namespace
    value     = "1"
  }
}

resource "aws_cloudwatch_log_metric_filter" "ingest_duration" {
  name           = "ingest-duration"
  log_group_name = local.worker_logs
  pattern        = "{ $.State.What = \"Ingest finished\" }"
  metric_transformation {
    name      = "IngestDurationSeconds"
    namespace = local.metric_namespace
    value     = "$.State.DurationSeconds"
    unit      = "Seconds"
  }
}

resource "aws_cloudwatch_log_metric_filter" "ingest_new" {
  name           = "ingest-new-jobs"
  log_group_name = local.worker_logs
  pattern        = "{ $.State.What = \"Ingest finished\" }"
  metric_transformation {
    name      = "IngestNewJobs"
    namespace = local.metric_namespace
    value     = "$.State.New"
  }
}

resource "aws_cloudwatch_log_metric_filter" "ingest_failed" {
  name           = "ingest-failed"
  log_group_name = local.worker_logs
  pattern        = "{ $.Category = \"FedTechSearch.Ingest.IngestWorker\" && $.LogLevel = \"Error\" }"
  metric_transformation {
    name      = "IngestFailed"
    namespace = local.metric_namespace
    value     = "1"
  }
}

resource "aws_cloudwatch_log_metric_filter" "digests_failed" {
  name           = "alert-digests-failed"
  log_group_name = local.worker_logs
  pattern        = "{ $.State.Failed > 0 }"
  metric_transformation {
    name      = "DigestsFailed"
    namespace = local.metric_namespace
    value     = "$.State.Failed"
  }
}

resource "aws_cloudwatch_log_metric_filter" "digest_run_failed" {
  name           = "alert-digest-run-failed"
  log_group_name = local.worker_logs
  pattern        = "{ $.Category = \"FedTechSearch.Ingest.AlertWorker\" && $.LogLevel = \"Error\" }"
  metric_transformation {
    name      = "DigestsFailed"
    namespace = local.metric_namespace
    value     = "1"
  }
}

# ---- Alarms ------------------------------------------------------------------------------

resource "aws_cloudwatch_metric_alarm" "ingest_stale" {
  alarm_name          = "${local.name}-no-ingest-24h"
  alarm_description   = "No successful ingest in 24 hours; search is serving old data."
  namespace           = local.metric_namespace
  metric_name         = "IngestSucceeded"
  statistic           = "Sum"
  period              = 86400
  evaluation_periods  = 1
  comparison_operator = "LessThanThreshold"
  threshold           = 1
  treat_missing_data  = "breaching"
  actions_enabled     = var.services_enabled
  alarm_actions       = [aws_sns_topic.alerts.arn]
  ok_actions          = [aws_sns_topic.alerts.arn]
}

resource "aws_cloudwatch_metric_alarm" "ingest_failed" {
  alarm_name          = "${local.name}-ingest-failed"
  alarm_description   = "An ingest run failed (see /fedtech/worker logs)."
  namespace           = local.metric_namespace
  metric_name         = "IngestFailed"
  statistic           = "Sum"
  period              = 3600
  evaluation_periods  = 1
  comparison_operator = "GreaterThanOrEqualToThreshold"
  threshold           = 1
  treat_missing_data  = "notBreaching"
  alarm_actions       = [aws_sns_topic.alerts.arn]
}

resource "aws_cloudwatch_metric_alarm" "digests_failed" {
  alarm_name          = "${local.name}-alert-digests-failed"
  alarm_description   = "Alert digests failed to send (retried every 15 minutes)."
  namespace           = local.metric_namespace
  metric_name         = "DigestsFailed"
  statistic           = "Sum"
  period              = 3600
  evaluation_periods  = 1
  comparison_operator = "GreaterThanOrEqualToThreshold"
  threshold           = 1
  treat_missing_data  = "notBreaching"
  alarm_actions       = [aws_sns_topic.alerts.arn]
}

resource "aws_cloudwatch_metric_alarm" "api_5xx" {
  alarm_name          = "${local.name}-api-5xx"
  alarm_description   = "API returned more than 10 server errors in 5 minutes."
  namespace           = "AWS/ApplicationELB"
  metric_name         = "HTTPCode_Target_5XX_Count"
  dimensions          = { LoadBalancer = aws_lb.main.arn_suffix }
  statistic           = "Sum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "GreaterThanThreshold"
  threshold           = 10
  treat_missing_data  = "notBreaching"
  alarm_actions       = [aws_sns_topic.alerts.arn]
}

resource "aws_cloudwatch_metric_alarm" "api_unhealthy" {
  alarm_name          = "${local.name}-api-no-healthy-targets"
  alarm_description   = "No healthy API task behind the load balancer for 10 minutes."
  namespace           = "AWS/ApplicationELB"
  metric_name         = "HealthyHostCount"
  dimensions          = { LoadBalancer = aws_lb.main.arn_suffix, TargetGroup = aws_lb_target_group.api.arn_suffix }
  statistic           = "Minimum"
  period              = 300
  evaluation_periods  = 2
  comparison_operator = "LessThanThreshold"
  threshold           = 1
  treat_missing_data  = "breaching"
  actions_enabled     = var.services_enabled
  alarm_actions       = [aws_sns_topic.alerts.arn]
  ok_actions          = [aws_sns_topic.alerts.arn]
}

resource "aws_cloudwatch_metric_alarm" "db_storage" {
  alarm_name          = "${local.name}-db-low-storage"
  alarm_description   = "Less than 2 GB free on the database."
  namespace           = "AWS/RDS"
  metric_name         = "FreeStorageSpace"
  dimensions          = { DBInstanceIdentifier = aws_db_instance.main.identifier }
  statistic           = "Minimum"
  period              = 300
  evaluation_periods  = 1
  comparison_operator = "LessThanThreshold"
  threshold           = 2 * 1024 * 1024 * 1024
  alarm_actions       = [aws_sns_topic.alerts.arn]
}

resource "aws_budgets_budget" "monthly" {
  name         = "${local.name}-monthly"
  budget_type  = "COST"
  limit_amount = tostring(var.monthly_budget)
  limit_unit   = "USD"
  time_unit    = "MONTHLY"

  notification {
    comparison_operator        = "GREATER_THAN"
    threshold                  = 80
    threshold_type             = "PERCENTAGE"
    notification_type          = "ACTUAL"
    subscriber_email_addresses = [var.alert_email]
  }

  notification {
    comparison_operator        = "GREATER_THAN"
    threshold                  = 100
    threshold_type             = "PERCENTAGE"
    notification_type          = "FORECASTED"
    subscriber_email_addresses = [var.alert_email]
  }
}
