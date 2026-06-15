# Meridian Assessment Helper

This repository contains a focused helper for **Layer 1 and Layer 2** of the SE assessment.

## What this tool does
- Uses environment variables for secrets (no key in code).
- Calls the health endpoint (`health` command).
- Calls a configurable Layer 1 endpoint (`layer1` command).
- Saves raw dataset bytes.
- Generates a Layer 1 proof file with byte count and SHA-256 hash.
- Runs a pluggable Layer 2 workflow (`layer2`) using env-provided key material, an explicit key endpoint, or auto-probed key endpoints (GET/POST).
- Generates Layer 2 decrypted artifact and proof hash outputs.
- Appends structured request logs to an NDJSON journal.

## Prerequisites
- .NET 10 SDK
- Assessment API key

## Environment variables
- `ASSESSMENT_API_KEY` (required for authenticated calls)
- `ASSESSMENT_BASE_URL` (optional, default is invitation base URL)
- `ASSESSMENT_LAYER1_PATH` (optional, default `api/v1/layer1`)
- `ASSESSMENT_OUTPUT_ROOT` (optional, default `artifacts/layer1`)
- `ASSESSMENT_LAYER2_KEY` (optional, direct key material for layer2)
- `ASSESSMENT_LAYER2_KEY_PATH` (optional, endpoint path to fetch key material)
- `ASSESSMENT_LAYER2_KEY_CANDIDATES` (optional, comma-separated fallback endpoint paths to probe when key path is not set)
- `ASSESSMENT_LAYER2_ALGORITHM` (optional, `xor` or `aes-cbc`, default `xor`)
- `ASSESSMENT_LAYER2_OUTPUT_ROOT` (optional, default `artifacts/layer2`)

PowerShell example:

`$env:ASSESSMENT_API_KEY="sa_..."`

## Run
- Health check: `dotnet run --project MeridianAssesment -- health`
- Layer 1 helper: `dotnet run --project MeridianAssesment -- layer1`
- Layer 2 helper: `dotnet run --project MeridianAssesment -- layer2`

## Produced artifacts
By default under `artifacts/layer1/`:
- `dataset.*` - raw bytes from Layer 1 endpoint
- `layer1-proof.json` - integrity proof payload
- `attempt-log.ndjson` - structured attempt journal

By default under `artifacts/layer2/`:
- `decrypted-dataset.json` - decrypted records artifact (base64 per record)
- `layer2-proof.json` - decrypted hash proof payload

## Assessment evidence checklist
- Keep commit history small and intentional.
- Record every endpoint assumption and response in `notes/attempt-journal.md`.
- Capture design choices and tradeoffs in `notes/tradeoffs.md`.
- Track dead ends in `notes/abandoned-approaches.md`.
- Submit repo URL as final assessment submission entry.
