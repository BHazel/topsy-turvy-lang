#!/usr/bin/env bash
#
# Installs the browsers needed by the Web Editor E2E tests, matching the Playwright package version
# the tests are built against.
#
# Playwright's bundled Node.js runs the installer, so PowerShell is not needed.
#
# Usage: scripts/install-playwright-browsers.sh

# Script fails on any error, unset variable or failed pipe command.
set -euo pipefail

REPOSITORY_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
TEST_PROJECT="${REPOSITORY_ROOT}/operetta/BWHazel.TopsyTurvy.WebEditor.E2ETests"
PLAYWRIGHT_DIR="${TEST_PROJECT}/bin/Debug/net11.0/.playwright"

# Resolves the name of the bundled Node.js directory from the host OS and CPU.
case "$(uname -m)" in
    arm64|aarch64) ARCH="arm64" ;;
    *)             ARCH="x64" ;;
esac

# System libraries are only installed on Linux, which may prompt for sudo.
INSTALL_ARGS=(install chromium)
case "$(uname -s)" in
    Darwin) PLATFORM="darwin-${ARCH}" ;;
    Linux)  PLATFORM="linux-${ARCH}"; INSTALL_ARGS+=(--with-deps) ;;
    *)      echo "Unsupported operating system: $(uname -s)" >&2; exit 1 ;;
esac

# Builds the test project so the installer matches the currently referenced package.
dotnet build "${TEST_PROJECT}"

"${PLAYWRIGHT_DIR}/node/${PLATFORM}/node" "${PLAYWRIGHT_DIR}/package/cli.js" "${INSTALL_ARGS[@]}"
