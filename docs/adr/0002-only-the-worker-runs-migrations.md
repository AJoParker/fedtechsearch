# 0002: Only the worker runs migrations

**Status:** accepted (2026-11)

## Context
Two processes use the same database. If both applied EF Core migrations at startup, they could
race to change the schema, and the API would need rights to alter tables.

## Decision
Only the worker host migrates (`DbInitializer.MigrateAsync`). The API waits until no migrations are
pending (`WaitForSchemaAsync`) and never changes the schema. On AWS, each deploy first runs the
worker image as a one-off task with `--migrate`; if it exits non-zero, the rollout stops before
any service changes.

## Consequences
- No schema races, and a failed migration never leaves a half-deployed system.
- Migrations must stay backward compatible for one release, because the old API keeps running
  while the migration task finishes.
- A database created by the early `EnsureCreated` code is baselined as `InitialCreate` automatically.
