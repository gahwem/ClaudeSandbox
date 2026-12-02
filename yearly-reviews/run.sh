#!/usr/bin/env bash
# Builds the UI into the backend and starts the app on http://127.0.0.1:5090 in demo mode
# (fictitious directory, login without password). See README.md for Windows / Entra ID login and LDAP.
set -euo pipefail
cd "$(dirname "$0")"

echo "Building the user interface…"
(cd frontend && npm install --no-audit --no-fund --silent && npm run build --silent)

echo "Starting on http://127.0.0.1:5090 (Ctrl+C to stop)"
cd backend/AnnualReview.Api
exec dotnet run --launch-profile http
