#!/bin/sh
set -eu

if [ -f /https/local-root-ca.crt ]; then
    cp /https/local-root-ca.crt /usr/local/share/ca-certificates/esports-training-local-root-ca.crt
    update-ca-certificates >/dev/null
fi

exec dotnet /app/EsportsTraining.Api.dll
