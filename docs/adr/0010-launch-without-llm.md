# 0010: Launch without the LLM fallback, Bedrock later

**Status:** accepted (2026-11)

## Context
The optional LLM fallback (0003) only has a local Ollama provider today. Running Ollama on AWS
needs a GPU instance, which would cost more than the rest of the project combined; CPU-only is too
slow.

## Decision
Launch rules-only (`Llm__Mode=Off`). Add Amazon Bedrock as a second provider later, if title
quality needs it: pay per request, only for low-confidence postings, with results cached through
the enrichment version.

## Consequences
- No extra cost or moving parts at launch.
- Until Bedrock is in place, the LLM fallback is described as optional, not as part of the live site.
