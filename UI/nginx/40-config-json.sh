#!/bin/sh
# Writes the SPA's runtime config from the container's environment, so one image runs against any API.
set -eu

: "${API_BASE_URL:?Set API_BASE_URL to the API's public origin, e.g. http://localhost:5080}"

# An origin only: no quotes, spaces or paths can reach the JSON below or the CSP header.
if ! printf '%s' "$API_BASE_URL" | grep -Eq '^https?://[A-Za-z0-9.-]+(:[0-9]+)?$'; then
    echo "API_BASE_URL must be an origin such as https://api.example.com, got: $API_BASE_URL" >&2
    exit 1
fi

printf '{\n  "apiBaseUrl": "%s"\n}\n' "$API_BASE_URL" > /usr/share/nginx/html/config.json
