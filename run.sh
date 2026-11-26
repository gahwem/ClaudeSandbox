#!/usr/bin/env bash
# Builds the UI into the backend and starts PracticeMate on http://127.0.0.1:5080
set -euo pipefail
cd "$(dirname "$0")"

echo "Building the user interface…"
(cd frontend && npm install --no-audit --no-fund --silent && npm run build --silent)

echo "Starting PracticeMate on http://127.0.0.1:5080 (Ctrl+C to stop)"
cd backend/PracticeMate.Api
exec dotnet run -c Release
