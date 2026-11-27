# Hakiri — Repository Rules

Read this before changing code or docs.

## Documentation freshness (mandatory)

Hakiri is a library and a sidecar. Its docs are part of the product. When a change affects behaviour, update the
docs in the same commit.

- **Public API change:** update `README.md`, the relevant `docs/*.md`, and `CHANGELOG.md`.
- **Sidecar protocol change:** update `src/Hakiri.Sidecar/SidecarProtocol.cs`, `docs/sidecar-protocol.md`,
  `examples/rust/`, and `CHANGELOG.md`. The docs test must keep passing.
- **Package or version change:** update `Directory.Build.props`, `CHANGELOG.md`, `README.md`, and `docs/index.md`.
- **New tool or adapter:** add it to `ToolCatalog`, `README.md`, `docs/tools.md`, `docs/architecture.md`, and
  `CHANGELOG.md`.
- **No host application names in Hakiri docs.** Hakiri is application-agnostic. Describe the host generically.
- **No secrets in examples.** Use placeholders such as `my-secret-value`, never a real token.

## Engineering

- TDD: write the failing test first, then the production code, then run the full suite.
- `dotnet test Hakiri.slnx -c Debug` must pass.
- `dotnet pack Hakiri.slnx -c Release` must succeed.
- The sidecar must keep stdout protocol-only and stderr for logs.
- No default policy that grants file edits, shell commands or network access.
- Installation requires explicit confirmation; sign-in is never automated.
- Redact secrets before logs, transcripts and diagnostics.

## Protocol invariants

- JSON-RPC 2.0, one JSON object per line.
- `SidecarProtocol` is the source of truth for the version, methods and events.
- `docs/sidecar-protocol.md` is the human specification.
- The docs test fails if a method, event or version is missing from the document.
- A breaking protocol change is a major version and must be called out in `CHANGELOG.md`.
