# Hakiri sidecar — Rust example

A minimal, persistent Rust client for `hakiri --stdio`. It is an example, not a published crate.

## Build and run

1. Build the sidecar from the repository root:

   ```bash
   dotnet publish src/Hakiri.Sidecar -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
   # or linux-x64 / osx-arm64 / osx-x64
   ```

2. Put `hakiri` (or `hakiri.exe`) on `PATH`, or set `HAKIRI_BIN` to its full path.

3. Run the example:

   ```bash
   cd examples/rust
   cargo run
   ```

## What it shows

- one long-lived child process
- JSON-RPC 2.0 over newline-delimited JSON
- `hello`, `setup`, `ask`, `shutdown`
- routing streaming events separately from the final response
- keeping stderr as logs

## Important rules

- Read stdout on a dedicated task in a real app.
- Never write logs to stdout.
- Always send `shutdown` and wait for the child.
- Correlate events by `requestId`.
- Restart with backoff if the child exits unexpectedly.
- Do not put secrets in `metadata`.

See [`docs/sidecar-protocol.md`](../../docs/sidecar-protocol.md) for the full protocol.
