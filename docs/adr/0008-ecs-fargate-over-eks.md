# 0008: ECS on Fargate over EKS

**Status:** accepted (2026-11)

## Context
Production runs two containers (API and worker) plus a one-off migration task, for a small
personal project with a budget of roughly $50 to $80 a month.

## Decision
ECS on Fargate: the API as a service behind an Application Load Balancer, the worker as one
always-on task (its `AlertWorker` checks every 15 minutes, so one long-running task is simpler
than several EventBridge schedules), and migrations as a one-off task per deploy. Tasks run in
public subnets with locked-down security groups, so there is no NAT gateway.

## Consequences
- No cluster to manage or upgrade; EKS's control plane alone would cost more than both tasks.
- Kubernetes skills and tooling don't apply; scaling options are simpler but enough here.
- Public IPs on tasks mean the security groups are the boundary: only the load balancer can reach
  the API, and nothing can reach the worker.
