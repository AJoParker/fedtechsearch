#!/usr/bin/env bash
# Registers a new revision of an ECS task definition family that differs from the latest one only
# in the container image, and prints the new revision's ARN. Terraform owns every other setting,
# so infrastructure changes reach the services on the next deploy.
#   usage: new-revision.sh <family> <image>
set -euo pipefail
family="$1"
image="$2"

aws ecs describe-task-definition --task-definition "$family" --query taskDefinition --output json \
  | jq --arg image "$image" '
      del(.taskDefinitionArn, .revision, .status, .requiresAttributes, .compatibilities,
          .registeredAt, .registeredBy, .deregisteredAt)
      | .containerDefinitions[0].image = $image' > "/tmp/$family.json"

aws ecs register-task-definition --cli-input-json "file:///tmp/$family.json" \
  --query taskDefinition.taskDefinitionArn --output text
