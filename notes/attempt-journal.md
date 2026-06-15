# Attempt Journal

Use one entry per notable attempt.

## Template
- Timestamp (UTC):
- Command run:
- Endpoint path:
- Expected result:
- Actual status/body summary:
- Rate-limit headers:
- Outcome:
- Next action:

## Entries

- Timestamp (UTC): 2026-06-15T13:44:00Z
- Command run: endpoint probing via PowerShell (`GET`/`OPTIONS` on common paths)
- Endpoint path: `/swagger*`, `/openapi*`, `/api-docs`, `/api/v1/*`
- Expected result: discover OpenAPI docs with full route list
- Actual status/body summary: docs routes returned 404; `GET /api/v1/dataset` returned 200; `GET /api/v1/submit` returned 405
- Rate-limit headers: observed intermittently during authenticated probing
- Outcome: confirmed Layer 1 dataset route is `api/v1/dataset`
- Next action: switch env config + fetch full paginated dataset

- Timestamp (UTC): 2026-06-15T13:51:00Z
- Command run: `dotnet run --project MeridianAssesment -- layer1`
- Endpoint path: `api/v1/dataset`
- Expected result: complete dataset retrieval + integrity proof
- Actual status/body summary: first implementation fetched only page 1 (25 records)
- Rate-limit headers: n/a for this run
- Outcome: identified pagination gap in Layer 1 implementation
- Next action: implement page iteration until `has_more=false`

- Timestamp (UTC): 2026-06-15T13:55:00Z
- Command run: `dotnet run --project MeridianAssesment -- layer1`
- Endpoint path: `api/v1/dataset?page={n}&page_size={m}`
- Expected result: complete dataset fetch across all pages
- Actual status/body summary: initially hit `429 Rate limit exceeded`; retry logic using `Retry-After` resolved it; final run saved 500 records across 20 pages
- Rate-limit headers: `Retry-After: 1` observed on 429
- Outcome: Layer 1 artifact generation completed successfully
- Next action: prepare Layer 1 submission payload/value

- Timestamp (UTC): 2026-06-15T14:34:00Z
- Command run: authenticated probing (`GET /api/v1/dataset/{id}`, `GET /api/v1/stats`, batch query variations)
- Endpoint path: `api/v1/dataset/{id}`, `api/v1/stats`, `api/v1/dataset?batch=true&range=...`
- Expected result: discover explicit Layer 2 key route from API hints
- Actual status/body summary: discovered dataset item route and stats route contracts; no explicit key issuance route confirmed yet
- Rate-limit headers: intermittent 429 during broader probing
- Outcome: shifted to pluggable Layer 2 implementation (env key + optional key endpoint path)
- Next action: obtain confirmed key contract, then run `layer2` with resolved key material

- Timestamp (UTC): 2026-06-15T15:23:00Z
- Command run: clean Layer 2 restart probe snapshot (captured raw headers/body to artifact files)
- Endpoint path: `/api/v1/stats`, `/api/v1/dataset?page=20&page_size=25`, `/api/v1/dataset/499`, `/api/v1/dataset?batch=true&range=400-499`, `POST /api/v1/submit` (known Layer1 hash)
- Expected result: discover key in headers, last page, last record, or Layer1 success response
- Actual status/body summary: captured complete probe evidence to `artifacts/layer2/restart-probe/`; no immediate key field observed in response surface
- Rate-limit headers: respected low-rate pacing (1.3s gaps)
- Outcome: restarted Layer2 analysis from baseline with reproducible artifacts
- Next action: inspect saved probe files and continue targeted key-discovery from those exact responses

