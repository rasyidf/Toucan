#!/usr/bin/env bash
set -euo pipefail

if [[ -z "${UPDATE_SIGNING_KEY:-}" ]]; then
  echo "::error::The UPDATE_SIGNING_KEY repository secret is required."
  exit 1
fi
umask 077
key=$(mktemp "${RUNNER_TEMP:-/tmp}/toucan-update-key.XXXXXX")
trap 'rm -f "$key"' EXIT
printf '%s\n' "$UPDATE_SIGNING_KEY" > "$key"
openssl dgst -sha256 -sign "$key" -out "$1.sig" "$1"
openssl dgst -sha256 -verify Toucan.Core/Updates/update-public.pem -signature "$1.sig" "$1"
