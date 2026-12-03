#!/usr/bin/env bash
# Points an ECS service at a task definition revision, waits until it is stable, and fails if the
# deployment circuit breaker rolled back to the previous revision instead.
#   usage: roll-out.sh <cluster> <service> <task-definition-arn>
set -euo pipefail
cluster="$1"
service="$2"
task_definition="$3"

aws ecs update-service --cluster "$cluster" --service "$service" --task-definition "$task_definition" \
  --query 'service.serviceName' --output text
aws ecs wait services-stable --cluster "$cluster" --services "$service"

running=$(aws ecs describe-services --cluster "$cluster" --services "$service" \
  --query 'services[0].taskDefinition' --output text)
if [ "$running" != "$task_definition" ]; then
  echo "::error::$service rolled back to $running (new revision failed health checks)."
  exit 1
fi
echo "$service is running $task_definition"
