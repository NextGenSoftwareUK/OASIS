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
exec dotnet NextGenSoftware.OASIS.Web10.WebAPI.dll
