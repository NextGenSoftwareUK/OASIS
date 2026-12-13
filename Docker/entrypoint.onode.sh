#!/bin/sh
if [ -n "$OASIS_DNA_JSON" ]; then
    # Railway caps one variable at 32,768 characters, so a larger DNA is split into OASIS_DNA_JSON, OASIS_DNA_JSON_2,
    # OASIS_DNA_JSON_3 ... and joined here in order. Scripts/DnaSync/railway-dna-sync.js writes the parts.
    {
        printf '%s' "$OASIS_DNA_JSON"
        part=2
        while eval "[ -n \"\${OASIS_DNA_JSON_$part:-}\" ]"; do
            eval "printf '%s' \"\$OASIS_DNA_JSON_$part\""
            part=$((part + 1))
        done
    } > /app/OASIS_DNA.json
    echo "OASIS_DNA.json written ($(wc -c < /app/OASIS_DNA.json) bytes from $((part - 1)) part(s))"
    # Everything started below (the API and the sandbox hosts) reads the whole DNA from OASIS_DNA_JSON, never a part.
    OASIS_DNA_JSON="$(cat /app/OASIS_DNA.json)"
    export OASIS_DNA_JSON
    while [ "$part" -gt 2 ]; do
        part=$((part - 1))
        unset "OASIS_DNA_JSON_$part"
    done
else
    echo "WARNING: OASIS_DNA_JSON not set - OASIS_DNA.json will not be written"
fi
# Native sandboxes refuse to start unless /data/COSMIC exists; a fresh volume does not have it.
if [ -d /data ] && [ ! -d /data/COSMIC ]; then
    mkdir -p /data/COSMIC && chmod 700 /data/COSMIC
fi
for value in "${OASIS_SANDBOX_IPFS:-false}" "${OASIS_SANDBOX_SOLID:-false}" "${OASIS_SANDBOX_POUCHDB:-false}" \
    "${OASIS_SANDBOX_ORBITDB:-false}" "${OASIS_SANDBOX_GUN:-false}" "${OASIS_SANDBOX_WAKU:-false}" "${OASIS_SANDBOX_DUCKDB:-false}" "${OASIS_SANDBOX_NATS:-false}" "${OASIS_SANDBOX_DAPR:-false}" "${OASIS_SANDBOX_OPENVINO:-false}" "${OASIS_SANDBOX_HOLONET:-false}"; do
    case "$value" in
        true|false) ;;
        *) echo "Invalid native sandbox runtime flag" >&2; exit 1 ;;
    esac
done
if [ "${OASIS_SANDBOX_IPFS:-false}" = true ] || [ "${OASIS_SANDBOX_SOLID:-false}" = true ] || \
    [ "${OASIS_SANDBOX_POUCHDB:-false}" = true ] || [ "${OASIS_SANDBOX_ORBITDB:-false}" = true ] || \
    [ "${OASIS_SANDBOX_GUN:-false}" = true ] || [ "${OASIS_SANDBOX_WAKU:-false}" = true ] || \
    [ "${OASIS_SANDBOX_DUCKDB:-false}" = true ] || [ "${OASIS_SANDBOX_NATS:-false}" = true ] || \
    [ "${OASIS_SANDBOX_DAPR:-false}" = true ] || [ "${OASIS_SANDBOX_OPENVINO:-false}" = true ] || \
    [ "${OASIS_SANDBOX_HOLONET:-false}" = true ]; then
    if [ ! -x /usr/local/bin/ipfs ]; then
        echo "OASIS_SANDBOX_* is enabled but this image was built with OASIS_SANDBOX_RUNTIMES=false" >&2; exit 1
    fi
    exec node /app/host-sandbox-ipfs.cjs
fi
exec dotnet NextGenSoftware.OASIS.API.ONODE.WebAPI.dll
