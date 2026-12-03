# 0003: Rules first, optional LLM fallback, qualifications never sent to an LLM

**Status:** accepted (2026-11)

## Context
Most federal tech postings are titled "IT Specialist (XYZ)". The real role, tech stack and
seniority are in the duties text. Filters only work if their values are clean and predictable.

## Decision
A rule engine (`RuleExtractor` with `taxonomy.json`) always runs. An LLM is an optional fallback
(`Llm__Mode=LowConfidence`) for postings the rules aren't sure about, and its answers are accepted
only if they match taxonomy values, so facets stay clean. The qualifications text is never sent to
an LLM (see 0004).

## Consequences
- Deterministic, testable, free results for most postings; tests include false-positive traps
  ("react to changing priorities", "the Spring semester").
- Fixing a tag is a JSON edit plus a taxonomy version bump, and "Wrong tag?" reports show what to fix.
- The LLM can't invent categories; at worst it leaves a posting as the rules classified it.
