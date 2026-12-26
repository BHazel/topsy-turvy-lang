#!/usr/bin/env bash
#
# Publishes BWHazel.TopsyTurvy.Embedded for iOS runtime identifiers and combines the dylib slices into a
# single XCFramework for hand-rolled Xcode consumption.
#
# Xcode runs this script before every build of the app, from the Theatre scheme pre-action, so it does
# nothing when the XCFramework is already newer than every source file it is built from.

# Script fails on any error, unset variable, or failed pipe command.
set -euo pipefail

# The physical path, as MSBuild fails to resolve project references through a symbolic link.
REPOSITORY_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
EMBEDDED_PROJECT="${REPOSITORY_ROOT}/operetta/BWHazel.TopsyTurvy.Embedded/BWHazel.TopsyTurvy.Embedded.csproj"
PUBLISH_ROOT="${REPOSITORY_ROOT}/operetta/BWHazel.TopsyTurvy.Embedded/bin/Release/net11.0"
SOURCE_HEADERS_DIR="${REPOSITORY_ROOT}/operetta/BWHazel.TopsyTurvy.Embedded/include"
HEADERS_DIR="${REPOSITORY_ROOT}/apps/apple/TopsyTurvy/Frameworks/include"
OUTPUT_DIR="${REPOSITORY_ROOT}/apps/apple/TopsyTurvy/Frameworks"
OUTPUT_XCFRAMEWORK="${OUTPUT_DIR}/TopsyTurvyToolchain.xcframework"

RIDS=("ios-arm64" "iossimulator-arm64")

# Determines if the XCFramework exists and is up-to-date.
# Uses sources it is built from to determine if anything has changed since the last build.
is_up_to_date() {
    local last_build_marker="${OUTPUT_XCFRAMEWORK}/Info.plist"
    [[ -f "${last_build_marker}" ]] || return 1

    # Where the sources of the XCFramework are.
    local search_paths=(
        "${REPOSITORY_ROOT}/operetta"
        "${HEADERS_DIR}/module.modulemap"
        "${BASH_SOURCE[0]}"
    )

    # Build output, test projects and hidden entries, none of which affect the XCFramework.
    local ignored_names=(
        -name 'bin'
        -o -name 'obj'
        -o -name '*Tests'
        -o -name '.*'
    )

    # Source files, plus directories so that deletions and renames are noticed.
    local tracked_entries=(
        -type d
        -o -name '*.cs'
        -o -name '*.csproj'
        -o -name '*.props'
        -o -name '*.targets'
        -o -name '*.h'
        -o -name '*.modulemap'
        -o -name '*.sh'
    )

    # Skips the ignored entries, then lists the tracked ones changed since the last build.
    local newer_sources
    newer_sources="$(find "${search_paths[@]}" \
        \( "${ignored_names[@]}" \) -prune \
        -o \( "${tracked_entries[@]}" \) -newer "${last_build_marker}" -print)"

    [[ -z "${newer_sources}" ]]
}

# Finds the .NET SDK.
# This is usually not on the PATH when the script is run from Xcode.
find_dotnet() {
    local dotnet_path
    for dotnet_path in \
        "$(command -v dotnet || true)" \
        "${DOTNET_ROOT:+${DOTNET_ROOT}/dotnet}" \
        /usr/local/share/dotnet/dotnet \
        "${HOME}/.dotnet/dotnet" \
        /opt/homebrew/bin/dotnet; do
        if [[ -n "${dotnet_path}" && -x "${dotnet_path}" ]]; then
            echo "${dotnet_path}"
            return 0
        fi
    done

    echo "error: Could not find the .NET SDK. Please install it or set DOTNET_ROOT." >&2
    return 1
}

if is_up_to_date; then
    echo "${OUTPUT_XCFRAMEWORK} is up to date."
    exit 0
fi

DOTNET="$(find_dotnet)"

for RID in "${RIDS[@]}"; do
    echo "Publishing ${RID}..."
    "${DOTNET}" publish "${EMBEDDED_PROJECT}" -r "${RID}" -c Release
done

# Resolves the published dylib path for a runtime identifier dynamically, rather than hard-coding
# the output filename, since a future .NET version may prepend "lib" to Unix native library output.
resolve_dylib() {
    local rid="$1"
    find "${PUBLISH_ROOT}/${rid}/publish" -maxdepth 1 -name "*.dylib" -print -quit
}

IOS_ARM64_DYLIB="$(resolve_dylib ios-arm64)"
IOSSIMULATOR_ARM64_DYLIB="$(resolve_dylib iossimulator-arm64)"

# Verify that all dylibs were found, otherwise exit with an error.
if [[ -z "${IOS_ARM64_DYLIB}" || -z "${IOSSIMULATOR_ARM64_DYLIB}" ]]; then
    echo "Could not locate a published dylib for one or more runtime identifiers." >&2
    exit 1
fi

# Stages a fresh copy of the canonical, portable C headers (owned by the Embedded project, not this app)
# into the location xcodebuild reads from.  Only the copied header tree is refreshed here: module.modulemap
# lives directly in HEADERS_DIR and is hand-maintained, since it is Clang/Xcode packaging metadata for this
# one Apple consumer, not a portable C artefact the Embedded project should own.
mkdir -p "${HEADERS_DIR}"
rm -rf "${HEADERS_DIR}/topsyturvy.h" "${HEADERS_DIR}/topsyturvy"
cp -R "${SOURCE_HEADERS_DIR}/topsyturvy.h" "${SOURCE_HEADERS_DIR}/topsyturvy" "${HEADERS_DIR}/"

rm -rf "${OUTPUT_XCFRAMEWORK}"

# Create the XCFramework from the dylib slices and their headers.
xcodebuild -create-xcframework \
    -library "${IOS_ARM64_DYLIB}" -headers "${HEADERS_DIR}" \
    -library "${IOSSIMULATOR_ARM64_DYLIB}" -headers "${HEADERS_DIR}" \
    -output "${OUTPUT_XCFRAMEWORK}"

echo "Built ${OUTPUT_XCFRAMEWORK}"
