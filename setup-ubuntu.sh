#!/usr/bin/env bash
# Run once in the Ubuntu WSL distribution as its normal user.
set -eo pipefail
. /etc/os-release
if [ "$ID" != ubuntu ] || [ "$(dpkg --print-architecture)" != amd64 ]; then
    echo "Use Ubuntu x86-64 under WSL 2." >&2
    exit 1
fi
foam=/usr/lib/openfoam/openfoam2406/etc/bashrc
if [ ! -r "$foam" ]; then
    sudo apt-get update
    sudo apt-get install -y curl ca-certificates gnupg
    repo=$(mktemp)
    trap 'rm -f "$repo"' EXIT
    curl -fsSL https://dl.openfoam.com/add-debian-repo.sh -o "$repo"
    sudo bash "$repo"
    sudo apt-get update
    sudo apt-get install -y openfoam2406-default
fi
set +e +o pipefail
source "$foam" || exit 1
set -e
for tool in blockMesh checkMesh snappyHexMesh simpleFoam icoFoam; do
    command -v "$tool" || exit 1
done
echo "OpenFOAM v2406 ready."
