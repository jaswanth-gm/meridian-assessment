# Abandoned Approaches

Track approaches that did not work and why.

## Template
- Attempt:
- Why it looked promising:
- Evidence it failed:
- What changed next:

## Entries

- Attempt: Rely on public API documentation routes only
- Why it looked promising: many services expose Swagger/OpenAPI at standard paths
- Evidence it failed: `/swagger*`, `/openapi*`, and `/api-docs` paths returned 404
- What changed next: moved to controlled authenticated route probing (`GET` + `OPTIONS`) and inferred valid endpoints from status/method behavior

- Attempt: Treat `api/v1/dataset` as a single-response full dataset
- Why it looked promising: initial 200 response contained valid data records
- Evidence it failed: response body included pagination fields (`has_more`, `page`, `page_size`, `total`)
- What changed next: implemented pagination loop to collect all pages and compute proof on full dataset

- Attempt: Immediate sequential page requests without backoff
- Why it looked promising: simple and fast implementation
- Evidence it failed: `429 Rate limit exceeded` response
- What changed next: added retry logic honoring `Retry-After` before continuing page fetches

