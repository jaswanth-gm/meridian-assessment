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

