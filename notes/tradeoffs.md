# Architecture and Tradeoffs

## Current approach (Layer 1 first)
- Single console app for fast iteration.
- Environment-variable configuration for security.
- Raw-byte preservation + SHA-256 proof for integrity verification.
- NDJSON attempt log for reproducible audit trail.

## Tradeoffs
- Fast implementation over full abstraction layers.
- Endpoint path is configurable because puzzle routes can vary.
- Minimal dependencies to reduce setup complexity.

## Future extensions (Layers 2-4)
- Add decrypt workflow after key-discovery endpoint is confirmed.
- Add record scanning utilities for Layer 3 answer extraction.
- Add analysis export helpers for Layer 4 narrative support.
