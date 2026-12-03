# 0007: Job pages rendered by the API instead of Angular SSR

**Status:** accepted (2026-11)

## Context
The Angular app renders in the browser, so crawlers and link previews see an empty page. Job
pages need real HTML with JSON-LD `JobPosting` to appear in Google's job search.

## Decision
Direct requests for `/jobs/{id}`, `/sitemap.xml` and `/robots.txt` go to the API (nginx locally,
CloudFront on AWS). The API takes the built `index.html`, fills in the title, meta tags, canonical
URL, Open Graph tags, JSON-LD and the job text, and Angular boots on top as usual. Closed jobs get
410 with `noindex` and no JSON-LD. Angular SSR was rejected: it needs a Node server and guards
around browser-only code (RxDB, localStorage).

## Consequences
- No extra server to run; clicks inside the app stay client-side.
- The shell is cached for only a minute, because `index.html` names hashed bundles that disappear
  after a web deploy.
- Only job pages are server-rendered; other routes are not indexed beyond the sitemap.
