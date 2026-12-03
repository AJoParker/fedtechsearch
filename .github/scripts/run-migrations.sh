#!/usr/bin/env bash
# Runs the one-off migrate task (worker image, --migrate) and fails unless it exits with 0, so a
# broken migration stops the deploy before any service rolls out.
#   usage: run-migrations.sh <cluster> <task-definition-arn> <subnets,comma,separated> <security-group>
set -euo pipefail
cluster="$1"
task_definition="$2"
subnets="$3"
security_group="$4"

task=$(aws ecs run-task --cluster "$cluster" --task-definition "$task_definition" --launch-type FARGATE \
  --network-configuration "awsvpcConfiguration={subnets=[$subnets],securityGroups=[$security_group],assignPublicIp=ENABLED}" \
  --query 'tasks[0].taskArn' --output text)
echo "Migrate task: $task"

aws ecs wait tasks-stopped --cluster "$cluster" --tasks "$task"

read -r exit_code reason < <(aws ecs describe-tasks --cluster "$cluster" --tasks "$task" \
  --query 'tasks[0].[containers[0].exitCode, stoppedReason]' --output text)
echo "Exit code: $exit_code ($reason)"
if [ "$exit_code" != "0" ]; then
  echo "::error::Migrations failed. Logs: CloudWatch log group /fedtech/worker, stream prefix worker/migrate."
  exit 1
fi
