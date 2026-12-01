#!/usr/bin/env bash
#
# Prints the UDID of an available iPhone simulator on the newest iOS runtime installed so builds and
# tests can target a simulator without naming a device explicitly.
#
# The chosen device and runtime are reported on stderr, leaving stdout for the UDID alone.

# Script fails on any error, unset variable, or failed pipe command.
set -euo pipefail

# Lists one line per iPhone as "<major> <minor> <udid> <name>", taking the iOS version from the
# section header above each device, e.g. "-- iOS 26.2 --".  Sections for other platforms, such as watchOS,
# reset the version so their devices are skipped.
IPHONES="$(xcrun simctl list devices available | awk '
    /^-- iOS [0-9]+(\.[0-9]+)* --$/ {
        split($3, version, ".")
        major = version[1]
        minor = (version[2] == "" ? 0 : version[2])
        next
    }
    /^-- / {
        major = ""
        next
    }
    major != "" && $1 == "iPhone" && match($0, /\([0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\)/) {
        udid = substr($0, RSTART + 1, RLENGTH - 2)
        name = substr($0, 1, RSTART - 1)
        gsub(/^[ \t]+|[ \t]+$/, "", name)
        print major, minor, udid, name
    }
')"

if [[ -z "${IPHONES}" ]]; then
    echo "No iOS simulator runtime with an iPhone is available." >&2
    exit 1
fi

# Sorts numerically by major then minor version so that, for example, 26.10 is newer than 26.2,
# then keeps the first iPhone listed for the newest version.
NEWEST="$(echo "${IPHONES}" | sort -s -n -k1,1 -k2,2 | awk -v last="" '
    { key = $1 "." $2 }
    key != last { first = $0; last = key }
    END { print first }
')"

read -r MAJOR MINOR UDID NAME <<< "${NEWEST}"
echo "Selected ${NAME} on iOS ${MAJOR}.${MINOR}" >&2
echo "${UDID}"
