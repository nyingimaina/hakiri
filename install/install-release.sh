#!/bin/sh
# Downloads a prebuilt hakiri for this machine from GitHub releases and puts it on PATH.
# For a target without the .NET SDK. Windows uses hakiri-<version>-setup.exe instead.
#
#   curl -fsSL https://raw.githubusercontent.com/nyingimaina/hakiri/master/install/install-release.sh | sh
#
# Options (environment):
#   HAKIRI_VERSION=0.3.1     release to install
#   HAKIRI_PREFIX=~/.local   where bin/hakiri goes
set -eu

VERSION="${HAKIRI_VERSION:-0.3.1}"
PREFIX="${HAKIRI_PREFIX:-$HOME/.local}"
BIN="$PREFIX/bin"
BASE="https://github.com/nyingimaina/hakiri/releases/download/v$VERSION"

case "$(uname -s)-$(uname -m)" in
  Linux-x86_64) RID=linux-x64 ;;
  Linux-aarch64|Linux-arm64) RID=linux-arm64 ;;
  Darwin-x86_64) RID=osx-x64 ;;
  Darwin-arm64) RID=osx-arm64 ;;
  *) echo "Unsupported platform: $(uname -s)-$(uname -m). See $BASE for the available files." >&2; exit 1 ;;
esac

fetch() {
  if command -v curl >/dev/null 2>&1; then curl -fsSL "$1" -o "$2"
  elif command -v wget >/dev/null 2>&1; then wget -qO "$2" "$1"
  else echo "curl or wget is required." >&2; exit 1
  fi
}

TMP=$(mktemp)
SUMS=$(mktemp)
trap 'rm -f "$TMP" "$SUMS"' EXIT

echo "Downloading hakiri $VERSION for $RID ..."
fetch "$BASE/hakiri-$RID" "$TMP"

if fetch "$BASE/SHA256SUMS" "$SUMS" 2>/dev/null; then
  EXPECTED=$(awk -v f="hakiri-$RID" '$2 == f { print $1 }' "$SUMS")
  if [ -n "$EXPECTED" ]; then
    if command -v sha256sum >/dev/null 2>&1; then
      ACTUAL=$(sha256sum "$TMP" | awk '{ print $1 }')
    else
      ACTUAL=$(shasum -a 256 "$TMP" | awk '{ print $1 }')
    fi
    [ "$ACTUAL" = "$EXPECTED" ] || { echo "Checksum mismatch for hakiri-$RID." >&2; exit 1; }
  fi
fi

chmod +x "$TMP"
"$TMP" --version

mkdir -p "$BIN"
mv "$TMP" "$BIN/hakiri"

for file in "$HOME/.profile" "$HOME/.bashrc" "$HOME/.zshrc"; do
  [ -f "$file" ] || continue
  grep -F "$BIN" "$file" >/dev/null 2>&1 && continue
  printf '\n# Hakiri\ncase ":$PATH:" in *":%s:"*) ;; *) export PATH="%s:$PATH" ;; esac\n' "$BIN" "$BIN" >> "$file"
done

echo ""
echo "Installed into $BIN/hakiri"
echo "Open a new shell, or run: export PATH=\"$BIN:\$PATH\""
