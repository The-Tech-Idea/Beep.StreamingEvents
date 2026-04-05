#!/usr/bin/env bash
# install.sh — Install beep-stream on Linux or macOS
#
# Usage:
#   curl -fsSL https://raw.githubusercontent.com/The-Tech-Idea/Beep.StreamingEvents/main/scripts/install.sh | bash
#   # or with a specific version:
#   bash install.sh 1.2.3
#
# The binary is installed to /usr/local/bin/beep-stream.
# Requires: curl, tar, and write access to /usr/local/bin (or run with sudo).

set -euo pipefail

VERSION="${1:-latest}"
REPO="The-Tech-Idea/Beep.StreamingEvents"
INSTALL_DIR="/usr/local/bin"

# ── Detect OS and architecture ────────────────────────────────────────────────
OS="$(uname -s | tr '[:upper:]' '[:lower:]')"
MACHINE="$(uname -m)"

case "$MACHINE" in
  x86_64)          ARCH="x64"   ;;
  aarch64 | arm64) ARCH="arm64" ;;
  *)
    echo "Error: unsupported architecture: $MACHINE" >&2
    exit 1
    ;;
esac

case "$OS" in
  linux)  RID="linux-${ARCH}"  ;;
  darwin) RID="osx-${ARCH}"    ;;
  *)
    echo "Error: unsupported OS: $OS" >&2
    exit 1
    ;;
esac

# ── Resolve latest version from GitHub API if needed ─────────────────────────
if [ "$VERSION" = "latest" ]; then
  VERSION="$(curl -fsSL "https://api.github.com/repos/${REPO}/releases/latest" \
    | grep '"tag_name"' \
    | sed -E 's/.*"tag_name": *"v?([^"]+)".*/\1/')"
  if [ -z "$VERSION" ]; then
    echo "Error: could not determine latest version from GitHub API." >&2
    exit 1
  fi
fi

ARCHIVE="beep-stream-${VERSION}-${RID}.tar.gz"
URL="https://github.com/${REPO}/releases/download/v${VERSION}/${ARCHIVE}"

echo "Installing beep-stream ${VERSION} for ${RID}..."
echo "  Download URL: ${URL}"

# ── Download and install ──────────────────────────────────────────────────────
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT

curl -fsSL "$URL" -o "${TMP}/${ARCHIVE}"
tar -xzf "${TMP}/${ARCHIVE}" -C "$TMP"

install -m 755 "${TMP}/beep-stream" "${INSTALL_DIR}/beep-stream"

echo "✓ beep-stream installed to ${INSTALL_DIR}/beep-stream"
echo "  Version: $(beep-stream --version 2>/dev/null || echo $VERSION)"
