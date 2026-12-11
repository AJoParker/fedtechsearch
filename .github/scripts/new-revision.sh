#!/usr/bin/env bash
# Registers a new revision of an ECS task definition family that differs from the latest one only
# in the container image, and prints the new revision's ARN. Terraform owns every other setting
# (tags included), so infrastructure changes reach the services on the next deploy.
#   usage: new-revision.sh <family> <image>
set -euo pipefail
family="$1"
image="$2"

aws ecs describe-task-definition --task-definition "$family" --include TAGS --output json \
  | jq --arg image "$image" '
      .taskDefinition
      | del(.taskDefinitionArn, .revision, .status, .requiresAttributes, .compatibilities,
            .registeredAt, .registeredBy, .deregisteredAt)
      | .containerDefinitions[0].image = $image' > "/tmp/$family.json"
tags=$(aws ecs describe-task-definition --task-definition "$family" --include TAGS --query tags --output json)
if [ "$tags" != "[]" ] && [ "$tags" != "null" ]; then
  jq --argjson tags "$tags" '. + {tags: $tags}' "/tmp/$family.json" > "/tmp/$family.tagged.json"
  mv "/tmp/$family.tagged.json" "/tmp/$family.json"
fi

aws ecs register-task-definition --cli-input-json "file:///tmp/$family.json" \
  --query taskDefinition.taskDefinitionArn --output text
