# Installing the `hakiri` CLI

`hakiri` is the sidecar: a JSON-RPC 2.0 process over stdin/stdout that any language can drive. The installer
publishes a self-contained single file (no .NET runtime needed on the target) and puts it on `PATH`, so every
project on the machine can call it by name.

## Download a prebuilt build (no .NET needed)

Every release carries a self-contained `hakiri` for each platform:

| Platform | Asset |
|---|---|
| Windows x64 | `hakiri-0.3.1-setup.exe` (installer) or `hakiri-win-x64.exe` (portable) |
| Linux x64 | `hakiri-linux-x64` |
| Linux arm64 | `hakiri-linux-arm64` |
| macOS Intel | `hakiri-osx-x64` |
| macOS Apple silicon | `hakiri-osx-arm64` |
| Any | `SHA256SUMS` |

<https://github.com/nyingimaina/hakiri/releases/tag/v0.3.1>

For Linux and macOS the one-liner chooses the right asset, verifies its checksum, installs to
`~/.local/bin/hakiri` and adds that folder to your shell profile:

```sh
curl -fsSL https://raw.githubusercontent.com/nyingimaina/hakiri/master/install/install-release.sh | sh
```

Pin a version or a location with environment variables:

```sh
HAKIRI_VERSION=0.3.1 HAKIRI_PREFIX=/opt/hakiri sh install/install-release.sh
```

Or do it by hand:

```sh
curl -fsSL -o hakiri https://github.com/nyingimaina/hakiri/releases/download/v0.3.1/hakiri-linux-x64
curl -fsSL -o SHA256SUMS https://github.com/nyingimaina/hakiri/releases/download/v0.3.1/SHA256SUMS
grep 'hakiri-linux-x64$' SHA256SUMS | sha256sum -c -
chmod +x hakiri && sudo mv hakiri /usr/local/bin/
hakiri --version
```

Windows portable (no installer, no PATH change):

```powershell
curl.exe -fsSLo hakiri.exe https://github.com/nyingimaina/hakiri/releases/download/v0.3.1/hakiri-win-x64.exe
.\hakiri.exe --version
```

## Windows

### Installer (recommended)

Download and run `hakiri-0.3.1-setup.exe` from the
[release page](https://github.com/nyingimaina/hakiri/releases/tag/v0.3.1). It needs no administrator rights:

- installs `hakiri.exe` to `%LOCALAPPDATA%\Programs\Hakiri`
- adds that folder to your **user** PATH (new terminals pick it up)
- adds an uninstaller under Settings → Apps and a Start Menu entry for the documentation
- removes its PATH entry and its files on uninstall

Silent install, for a script or an image build:

```powershell
.\hakiri-0.3.1-setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=path
```

The installer is built from this repository with `installer\build.ps1` (publishes the sidecar, then runs Inno Setup).

### From source

```powershell
.\install\install.ps1
```

- Publishes `win-x64` (or `win-arm64`) and copies `hakiri.exe` to `%LOCALAPPDATA%\Hakiri\bin`.
- Adds that folder to your **user** `PATH`; new terminals pick it up, the current one is updated too.
- Prints the installed version.

Options:

```powershell
.\install\install.ps1 -Prefix D:\tools\hakiri     # choose the folder
.\install\install.ps1 -Binary .\dist\hakiri.exe  # use a prebuilt file instead of publishing
.\install\install.ps1 -NoPath                    # copy only, leave PATH alone
.\install\install.ps1 -SkipPublish               # re-register a binary that is already installed
```

## Linux and macOS

```sh
chmod +x install/install.sh
./install/install.sh
```

- Publishes `linux-x64`, `linux-arm64`, `osx-x64` or `osx-arm64` from `uname`.
- Copies the binary to `~/.local/bin/hakiri` (override with `HAKIRI_PREFIX`).
- Adds that folder to `~/.profile`, `~/.bashrc` and `~/.zshrc` where they exist, guarded so it is added once.
- Needs the .NET 10 SDK only to *publish*. Set `HAKIRI_BINARY=/path/to/hakiri` to install a prebuilt file.

Open a new shell after installing. To use it immediately in the same shell:

```sh
export PATH="$HOME/.local/bin:$PATH"
```

## Verify

```bash
hakiri --version
hakiri --help
```

## See which models you can pick

```bash
hakiri --models
```

One JSON object on stdout:

```json
{
  "version": "0.3.0",
  "model": null,
  "tools": [
    {
      "id": "openai-compatible",
      "title": "OpenAI-compatible API",
      "found": true,
      "ready": true,
      "listsModels": true,
      "models": ["gpt-4o-mini", "gpt-4.1-mini"],
      "error": null
    }
  ]
}
```

- A tool that cannot enumerate models reports `listsModels: false`.
- A tool that is present but unreachable keeps its empty list and puts the reason in `error`; the run still exits `0`.
- A tool that is not installed is reported with `found: false` and is not asked.
- The OpenAI-compatible and Ollama entries read `GET /models`, which is the standard OpenAI surface.

Use the chosen id with `--model`:

```bash
hakiri --model gpt-4.1-mini
```

## Uninstall

```powershell
Remove-Item -Recurse "$env:LOCALAPPDATA\Hakiri"
# then remove that folder from your user PATH
```

```sh
rm -rf "${HAKIRI_PREFIX:-$HOME/.local}/bin/hakiri"
# then remove the Hakiri block from ~/.profile, ~/.bashrc or ~/.zshrc
```

## Notes

- `hakiri` with no arguments speaks JSON-RPC on stdin/stdout; it is not an interactive shell.
- stdout is protocol only. Logs and `--help` go to stderr so a client can parse stdout safely.
- `--models` is the one command that prints human/protocol JSON to stdout and exits without reading stdin.
