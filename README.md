# Meridian Assessment Helper

This repository contains a focused helper for **Layer 1** of the SE assessment.

## What this tool does
- Uses environment variables for secrets (no key in code).
- Calls the health endpoint (`health` command).
- Calls a configurable Layer 1 endpoint (`layer1` command).
- Saves raw dataset bytes.
- Generates a Layer 1 proof file with byte count and SHA-256 hash.
- Appends structured request logs to an NDJSON journal.

## Prerequisites
- .NET 10 SDK
- Assessment API key

## Environment variables
- `ASSESSMENT_API_KEY` (required for `layer1`)
- `ASSESSMENT_BASE_URL` (optional, default is invitation base URL)
- `ASSESSMENT_LAYER1_PATH` (optional, default `api/v1/layer1`)
- `ASSESSMENT_OUTPUT_ROOT` (optional, default `artifacts/layer1`)

PowerShell example:

`$env:ASSESSMENT_API_KEY="sa_..."`

## Run
- Health check: `dotnet run --project MeridianAssesment -- health`
- Layer 1 helper: `dotnet run --project MeridianAssesment -- layer1`

## Produced artifacts
By default under `artifacts/layer1/`:
- `dataset.*` - raw bytes from Layer 1 endpoint
- `layer1-proof.json` - integrity proof payload
- `attempt-log.ndjson` - structured attempt journal

## Assessment evidence checklist
- Keep commit history small and intentional.
- Record every endpoint assumption and response in `notes/attempt-journal.md`.
- Capture design choices and tradeoffs in `notes/tradeoffs.md`.
- Track dead ends in `notes/abandoned-approaches.md`.
- Submit repo URL as final assessment submission entry.
