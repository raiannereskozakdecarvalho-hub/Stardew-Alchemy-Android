#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 4 ]]; then
    echo "Usage: $0 UPSTREAM_CHECKOUT ANDROID_REFERENCES ORIGINAL_NEXUS_ZIP OUTPUT_DIRECTORY" >&2
    exit 2
fi

port=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
upstream=$(realpath -e -- "$1")
refs=$(realpath -e -- "$2")
original=$(realpath -e -- "$3")
mkdir -p -- "$4"
output=$(realpath -e -- "$4")
commit=0c1d0504d01744fc1f2d6ce358224066e8d26122
release_path='_releases/Release/ManaBarAPI 1.0.0.zip'
name=ManaBarAPI-1.8.0-Android-experimental.2.zip
dotnet_command=${DOTNET_COMMAND:-dotnet}

staging=$(mktemp -d -- "$output/.manabar-build.XXXXXXXX")
trap 'rm -rf -- "$staging"' EXIT
mkdir "$staging/source" "$staging/refs"
git -C "$upstream" archive "$commit" LICENSE.txt WizardryManaBar MoonShared MoonSharedSpaceCore |
    tar -xf - -C "$staging/source"
git -C "$upstream" show "$commit:$release_path" > "$staging/original-upstream.zip"
(
    cd "$staging/source"
    export GIT_CEILING_DIRECTORIES="$staging"
    git apply --check "$port/source.patch"
    git apply "$port/source.patch"
)

"$dotnet_command" build "$port/tools/PrepareSpaceCore.csproj" -c Release --artifacts-path "$staging/tools"
"$dotnet_command" "$staging/tools/bin/PrepareSpaceCore/release/PrepareSpaceCore.dll" "$refs" "$staging/refs/SpaceCore.dll"

"$dotnet_command" build "$port/ManaBarAPI.Android.csproj" -c Release --artifacts-path "$staging/build" \
    -p:ManaSourceRoot="$staging/source" -p:AndroidReferences="$refs" \
    -p:SpaceCoreBuildReference="$staging/refs/SpaceCore.dll"

built="$staging/build/bin/ManaBarAPI.Android/release"
python3 "$port/package.py" "$original" "$staging/original-upstream.zip" "$staging/source" "$port" "$built" "$staging/$name"

"$dotnet_command" build "$port/verify/Verify.csproj" -c Release --artifacts-path "$staging/tests"
"$dotnet_command" "$staging/tests/bin/Verify/release/Verify.dll" "$refs" "$staging/$name" "$original"

(cd "$staging" && sha256sum "$name") > "$staging/$name.sha256"
mv -fT -- "$staging/$name" "$output/$name"
mv -fT -- "$staging/$name.sha256" "$output/$name.sha256"
(cd "$output" && sha256sum --strict --check "$name.sha256")
