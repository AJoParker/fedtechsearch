# 0001: All-.NET backend with a separate worker host

**Status:** accepted (2026-11)

## Context
The backend does two different jobs: answering searches quickly, and long-running background work
(pulling USAJOBS every 6 hours, enrichment, the daily stats snapshot, alert digests every 15
minutes). Both share the same model, database code and taxonomy.

## Decision
Everything server-side is .NET 10. `FedTechSearch.Core` (no dependencies) holds the model,
taxonomy and enrichment rules; `FedTechSearch.Data` holds EF Core, search, ingest and email; two
hosts use them: the minimal API (`FedTechSearch.Api`) and a worker host (`FedTechSearch.Ingest`)
running `IngestWorker` and `AlertWorker`.

## Consequences
- One language, one test setup, shared code without a network boundary between services.
- Background work can't slow down or crash the API, and the two scale and deploy separately
  (one API service, one worker task on AWS).
- The worker is a long-running process, not a scheduled job; see 0008 for how it runs on AWS.
