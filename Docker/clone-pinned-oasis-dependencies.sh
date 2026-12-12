#!/usr/bin/env sh
set -eu

if [ "$#" -ne 1 ]; then
    echo "Usage: $0 <dependency-manifest>" >&2
    exit 2
fi

manifest="$1"
if [ ! -f "${manifest}" ]; then
    echo "Dependency manifest not found: ${manifest}" >&2
    exit 2
fi

# shellcheck disable=SC1090
. "${manifest}"

: "${GITHUB_PAT:?GITHUB_PAT must hold a token that can read the private NextGenSoftwareUK repositories}"

# The token reaches git only through this credential helper, which reads it from
# the environment when GitHub asks for it. It is never part of a clone URL, so it
# is not written into each checkout's .git/config (and so into the image) and
# does not appear in process listings or git error messages.
git_with_token() {
    git -c credential.helper=         -c 'credential.https://github.com.helper=!f() { if [ "$1" = get ]; then echo username=x-access-token; echo "password=${GITHUB_PAT}"; fi; }; f'         "$@"
}

# Railway receives the parent repository without populated private submodules.
# Check out the exact revisions tested together instead of each repository's
# moving default branch, which can produce an internally inconsistent build.
clone_at() {
    repository="$1"
    destination="$2"
    revision="$3"
    git_with_token clone --no-checkout "https://github.com/NextGenSoftwareUK/${repository}.git" "${destination}"
    # A manifest commit may be available without being advertised by a branch.
    # Fetch that exact object unconditionally before checking out the pin.
    git_with_token -C "${destination}" fetch --no-tags origin "${revision}"
    git -C "${destination}" checkout --detach "${revision}"
}

rm -rf \
    "OASIS Architecture/NextGenSoftware.OASIS.API.Core" \
    "ONODE/NextGenSoftware.OASIS.API.ONODE.Core" \
    "ONODE/ONODEManager" \
    "STAR ODK" \
    "WEB6" \
    "OASIS Omniverse/OGEngineClient" \
    "HoloNET-ORM"

clone_at OASIS-API-Core "OASIS Architecture/NextGenSoftware.OASIS.API.Core" "${OASIS_API_CORE_COMMIT}"
clone_at OASIS-ONODE-Core "ONODE/NextGenSoftware.OASIS.API.ONODE.Core" "${OASIS_ONODE_CORE_COMMIT}"
clone_at ONODEManager "ONODE/ONODEManager" "${ONODE_MANAGER_COMMIT}"
clone_at STAR-ODK "STAR ODK" "${STAR_ODK_COMMIT}"
clone_at OASIS-WEB6 "WEB6" "${OASIS_WEB6_COMMIT}"
clone_at OGEngineClient "OASIS Omniverse/OGEngineClient" "${OGENGINE_CLIENT_COMMIT}"
clone_at HoloNET-ORM "HoloNET-ORM" "${HOLONET_ORM_COMMIT}"
