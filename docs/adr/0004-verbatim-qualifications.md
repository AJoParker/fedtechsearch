# 0004: Verbatim rule for qualifications

**Status:** accepted (2026-11)

## Context
Qualifications are the legal requirements for a job (specialized experience per grade, education,
time in grade). USAJOBS shows them as one block of text that is hard to read. Rewording them, by
code or by an LLM, could change what someone needs to qualify.

## Decision
`QualificationParser` only splits and labels the text; it never writes its own wording. Every
extracted item must pass `Verbatim.Contains` against the source, or it is dropped (and logged).
If a posting doesn't match a known pattern, the page shows the original text. No LLM is used.

## Consequences
- Readers get structure (per grade, education, competencies, notes) with the posting's exact words.
- Some postings fall back to the original text; new patterns are added with a verbatim fixture in
  `tests/fixtures/qualifications/` and an `AlgorithmVersion` bump so stored jobs re-parse.
