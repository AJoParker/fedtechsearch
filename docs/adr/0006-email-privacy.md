# 0006: Double opt-in, hashed tokens, never logging email addresses

**Status:** accepted (2026-11)

## Context
Email alerts are the first time the app stores personal data. Sign-up forms are also a classic way
to spam people or find out who uses a service.

## Decision
- Double opt-in: nothing is sent until the address confirms, and every new alert is confirmed
  separately, so nobody can attach searches to someone else's address.
- No passwords: emailed sign-in links. Tokens are 32 random bytes, emailed once, stored only as
  SHA-256 hashes, with short lifetimes (confirm 48 h, sign-in 1 h, session 12 h).
- Sign-up and sign-in answer the same for known and unknown addresses; rate limits per client and
  per address.
- Email addresses are never logged, not even inside exception messages: logs carry subscriber and
  alert IDs plus the error type.
- One-click unsubscribe (RFC 8058) and "Delete all my data".

## Consequences
- A database leak doesn't expose usable links; logs can be shared freely.
- Debugging a delivery problem means looking up the subscriber ID, not grepping for an address.
