# 0005: Postgres for search, including radius search in SQL

**Status:** accepted (2026-11)

## Context
Search needs full-text matching, many filters with facet counts, and "within 50 miles of
Houston, TX". The data set is small (a few thousand active postings).

## Decision
Use PostgreSQL for everything: a full-text GIN index on `SearchText`, array columns with GIN
indexes for tech, states and seniority, and a `job_locations` table with coordinates. The haversine
distance is LINQ built from `Math.*` calls that EF Core translates to SQL. No Elasticsearch,
OpenSearch or PostGIS.

## Consequences
- One data store to run, back up and pay for (one small RDS instance).
- Facet counts are computed over the filtered set in memory, which is fine at this size and would
  need revisiting at hundreds of thousands of rows.
- Places are resolved from our own `job_locations` rows, so there is no geocoding service.
