#!/bin/sh
# Installs the `hakiri` sidecar and puts it on PATH.
#
#   ./install/install.sh
#   HAKIRI_PREFIX=/opt/hakiri ./install/install.sh
#   HAKIRI_BINARY=./dist/hakiri ./install/install.sh
#
# A self-contained single file is published for this machine, copied to <prefix>/bin/hakiri,
# and that folder is added to ~/.profile, ~/.bashrc and ~/.zshrc when they exist.
set -eu

PREFIX="${HAKIRI_PREFIX:-$HOME/.local}"
BIN="$PREFIX/bin"
ROOT=$(CDPATH= cd -- "$(dirname -- "$0")/.." && pwd)

case "$(uname -s)-$(uname -m)" in
  Linux-x86_64) RID=linux-x64 ;;
  Linux-aarch64|Linux-arm64) RID=linux-arm64 ;;
  Darwin-x86_64) RID=osx-x64 ;;
  Darwin-arm64) RID=osx-arm64 ;;
  *) echo "Unsupported platform: $(uname -s)-$(uname -m)" >&2; exit 1 ;;
esac

mkdir -p "$BIN"

if [ -n "${HAKIRI_BINARY:-}" ]; then
  cp "$HAKIRI_BINARY" "$BIN/hakiri"
else
  command -v dotnet >/dev/null 2>&1 || {
    echo "dotnet is required to publish from source. Install the .NET 10 SDK, or set HAKIRI_BINARY to a prebuilt file." >&2
    exit 1
  }
  OUT="$PREFIX/publish"
  echo "Publishing $RID to $OUT ..."
  dotnet publish "$ROOT/src/Hakiri.Sidecar/Hakiri.Sidecar.csproj" -c Release -r "$RID" \
    --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o "$OUT"
  cp "$OUT/hakiri" "$BIN/hakiri"
fi

chmod +x "$BIN/hakiri"
VERSION=$("$BIN/hakiri" --version)

if [ "$BIN" != "$HOME/.local/bin" ] || ! printf '%s' "$PATH" | tr ':' '\n' | grep -qx "$BIN"; then
  for file in "$HOME/.profile" "$HOME/.bashrc" "$HOME/.zshrc"; do
    [ -f "$file" ] || continue
    grep -F "$BIN" "$file" >/dev/null 2>&1 && continue
    printf '\n# Hakiri\ncase ":$PATH:" in *":%s:"*) ;; *) export PATH="%s:$PATH" ;; esac\n' "$BIN" "$BIN" >> "$file"
  done
fi

echo ""
echo "Installed $VERSION"
echo "Binary: $BIN/hakiri"
echo "Open a new shell, or run: export PATH=\"$BIN:\$PATH\""
