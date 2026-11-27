# Hakiri Sidecar Protocol

**Protocol version:** `1.0`  
**Transport:** JSON-RPC 2.0 over newline-delimited JSON (NDJSON) on stdin/stdout  
**Executable:** `hakiri`  
**Status:** v1

## 1. What this is

`hakiri` is a small sidecar process for applications that are not .NET. It wraps the Hakiri toolkit and exposes
tool detection, setup, prompts, streaming and cancellation over a simple local pipe.

It is designed for a desktop app that owns the child process:

- the host starts `hakiri --stdio` once;
- the host writes one JSON-RPC request per line to stdin;
- the sidecar writes one JSON-RPC message per line to stdout;
- logs go to stderr only;
- closing stdin, `shutdown`, or process exit ends the sidecar.

## 2. Transport rules

- **Encoding:** UTF-8, no BOM.
- **Framing:** exactly one JSON object per line (`\n`). JSON strings escape embedded newlines.
- **stdout:** protocol messages only. Never logs, warnings, banners or prompts.
- **stderr:** human-readable logs. The host may show them or discard them.
- **Line size:** keep requests under 1 MB. The sidecar rejects oversized prompts with `PromptTooLarge`.
- **Ordering:** responses and events are written in the order they occur. A host must correlate by `id` /
  `requestId`.
- **Blank lines:** ignored.

## 3. Lifecycle

```text
host spawns:  hakiri --stdio [--config path] [--model name] [--prefer-local]
              [--max-concurrent n] [--log-level level]

host → sidecar:  hello
sidecar → host:  result { protocolVersion, hakiriVersion, platform, ... }

host → sidecar:  setup
sidecar → host:  result { ready, summary, tools, nextSteps }

host → sidecar:  ask { id, prompt, ... }
sidecar → host:  event { requestId, event: "text", ... }
sidecar → host:  event { requestId, event: "completed", ... }  (or result)
sidecar → host:  result { text, usage, sessionId, ... }

host → sidecar:  shutdown
sidecar → host:  result { ok: true }
sidecar exits.
```

- EOF on stdin is a shutdown.
- `shutdown` stops accepting new work, cancels in-flight asks, waits briefly for them, then exits.
- The sidecar does not daemonize. The host owns the process.

## 4. Versioning

- `hello` returns `protocolVersion`.
- The host should reject an incompatible major version and show a clear message.
- Additive fields are allowed within a minor version.
- Removing or renaming a method, event or field is a breaking change.

## 5. Requests and responses

### Envelope

Request:

```json
{"jsonrpc":"2.0","id":"1","method":"ping","params":{}}
```

Success:

```json
{"jsonrpc":"2.0","id":"1","result":{"pong":true,"utc":"2026-11-27T10:00:00Z"}}
```

Error:

```json
{"jsonrpc":"2.0","id":"1","error":{"code":-32000,"message":"No AI tool is ready.","data":{"code":"NoTool"}}}
```

- `id` may be a string or number. `ask` requires an `id`.
- Requests without an `id` are notifications. The sidecar only accepts notifications for events, not for `ask`.
- Standard JSON-RPC error codes plus a stable `data.code`.

## 6. Methods

| Method | Purpose |
|---|---|
| `hello` | Handshake, versions, capabilities |
| `setup` | Detect tools and return the plan |
| `refresh` | Re-detect tools |
| `ask` | Run a prompt, stream events, return the result |
| `cancel` | Cancel an in-flight `ask` |
| `install` | Run one safe install step after confirmation |
| `shutdown` | Graceful exit |
| `ping` | Liveness |

### 6.1 `hello`

Request:

```json
{"jsonrpc":"2.0","id":"1","method":"hello","params":{"protocolVersion":"1.0"}}
```

Result:

```json
{
  "protocolVersion": "1.0",
  "hakiriVersion": "0.3.0",
  "platform": "Microsoft Windows 10.0.26100 X64",
  "capabilities": ["stdin-stdio", "streaming", "cancel", "install", "transcripts"],
  "methods": ["hello", "setup", "refresh", "ask", "cancel", "install", "shutdown", "ping"],
  "events": ["started", "text", "thinking", "tool-started", "tool-finished", "usage", "completed", "failed"]
}
```

The host should compare `protocolVersion` with the version it supports. A mismatch is not fatal for a compatible
minor version, but the host must warn.

### 6.2 `setup`

Request:

```json
{"jsonrpc":"2.0","id":"2","method":"setup","params":{"refresh":false,"preferLocal":false,"model":"sonnet"}}
```

Result:

```json
{
  "ready": true,
  "summary": "Using Claude Code (2.1.332), signed in.",
  "selectedTool": "claude-code",
  "nextSteps": [],
  "tools": [
    {
      "id": "claude-code",
      "title": "Claude Code",
      "found": true,
      "version": "2.1.332",
      "command": "claude",
      "auth": "SignedIn",
      "ready": true,
      "nextSteps": []
    },
    {
      "id": "codex",
      "title": "OpenAI Codex CLI",
      "found": false,
      "version": null,
      "command": null,
      "auth": "Unknown",
      "ready": false,
      "nextSteps": [
        {
          "title": "Install Codex CLI",
          "description": "Requires Node.js.",
          "command": "npm install -g @openai/codex",
          "url": null,
          "platform": "any",
          "canRun": true
        }
      ]
    }
  ]
}
```

`setup` caches the result. `refresh` or `setup` with `refresh:true` re-detects.

### 6.3 `ask`

Request:

```json
{
  "jsonrpc":"2.0",
  "id":"3",
  "method":"ask",
  "params":{
    "prompt":"Explain what this repository does.",
    "system":"You are a careful assistant.",
    "model":"sonnet",
    "toolId":"claude-code",
    "workingDirectory":"C:\\work\\shop",
    "timeoutSeconds":300,
    "stream":true,
    "sessionId":null,
    "maxOutputTokens":2000,
    "maxCostUsd":0.25,
    "metadata":{"app":"shop"}
  }
}
```

| Field | Required | Meaning |
|---|---|---|
| `prompt` | yes | The user message |
| `system` | no | System prompt |
| `model` | no | Model override |
| `toolId` | no | Use a ready tool other than the selected one |
| `workingDirectory` | no | Folder hint for CLI tools |
| `timeoutSeconds` | no | 1–3600, default 300 |
| `stream` | no | Default `true` |
| `sessionId` | no | Resume an earlier session where supported |
| `maxOutputTokens` | no | Output budget |
| `maxCostUsd` | no | Cost budget |
| `metadata` | no | String-to-string correlation data; never secrets |

Result:

```json
{
  "text": "This repository contains...",
  "structured": null,
  "usage": {
    "inputTokens": 120,
    "outputTokens": 340,
    "cacheReadTokens": null,
    "cacheWriteTokens": null,
    "requests": 1,
    "costUsd": 0.012,
    "totalTokens": 460
  },
  "sessionId": "abc123",
  "durationMs": 4210,
  "models": ["sonnet"]
}
```

When `stream` is `false`, the sidecar returns the result without events.

When `stream` is `true`, the sidecar sends events and then a JSON-RPC result or error. The result is authoritative.

### 6.4 `cancel`

Request:

```json
{"jsonrpc":"2.0","id":"4","method":"cancel","params":{"requestId":"3"}}
```

Result:

```json
{"jsonrpc":"2.0","id":"4","result":{"cancelled":true}}
```

The `ask` request will then receive an error with `data.code = "Cancelled"` or a partial result, depending on the
runtime. A host must treat the `ask` response as final and ignore late events after cancellation.

### 6.5 `install`

Request:

```json
{"jsonrpc":"2.0","id":"5","method":"install","params":{"toolId":"codex","stepIndex":0,"confirm":true}}
```

Result:

```json
{"jsonrpc":"2.0","id":"5","result":{"success":true,"command":"npm install -g @openai/codex","output":"...","error":""}}
```

Rules:

- `confirm` must be exactly `true`.
- `stepIndex` refers to the platform-filtered install steps from `setup`.
- Only steps marked `canRun` are executed.
- Interactive sign-in steps are never executed. The host shows the command and URL.

### 6.6 `ping`

```json
{"jsonrpc":"2.0","id":"6","method":"ping","params":{}}
```

Result:

```json
{"jsonrpc":"2.0","id":"6","result":{"pong":true,"utc":"2026-11-27T10:00:00Z"}}
```

### 6.7 `shutdown`

```json
{"jsonrpc":"2.0","id":"7","method":"shutdown","params":{}}
```

Result:

```json
{"jsonrpc":"2.0","id":"7","result":{"ok":true}}
```

The sidecar exits after the response.

## 7. Events

Events are JSON-RPC notifications with `method: "event"`:

```json
{"jsonrpc":"2.0","method":"event","params":{
  "requestId":"3",
  "event":"text",
  "data":{"text":"Hel"}
}}
```

| Event | Data |
|---|---|
| `started` | `{ runtime, model }` |
| `text` | `{ text }` |
| `thinking` | `{ text }` |
| `tool-started` | `{ id, name, arguments }` |
| `tool-finished` | `{ id, success, summary }` |
| `usage` | usage object |
| `completed` | full result object (same shape as the `ask` result) |
| `failed` | `{ code, message }` |

`completed` is an event for live UI. The JSON-RPC result for `ask` is still sent and is the final answer.

## 8. Errors

Standard codes:

| Code | Meaning |
|---|---|
| `-32700` | Parse error |
| `-32600` | Invalid request |
| `-32601` | Method not found |
| `-32602` | Invalid params |
| `-32603` | Internal error |
| `-32000` | Application error |

Application `data.code` values:

```text
ParseError
DuplicateRequestId
NoTool
ConfirmationRequired
UnknownTool
UnknownStep
InteractiveStep
PromptTooLarge
Cancelled
InvalidParams
Unauthorized
Forbidden
NotFound
RateLimited
Timeout
Unavailable
Stalled
BudgetExceeded
UnsupportedOutput
ToolDenied
PolicyDenied
ProviderError
```

The host maps these to a plain-language message and a next step.

## 9. Sessions

- `ask` may include `sessionId`.
- The result returns the `sessionId` to reuse.
- Claude Code and opencode support resume.
- Codex and Gemini currently ignore the session ID; the result says so by returning `null`.

A persistent sidecar process is not automatically a persistent model session. The host must store and resend the
`sessionId`.

## 10. Concurrency, backpressure and limits

- Multiple `ask` requests may be in flight.
- The sidecar limits concurrency per tool (`--max-concurrent`, default 1).
- `install` is serialized.
- The sidecar awaits every stdout write. If the host stops reading, the sidecar blocks instead of buffering without
  bound.
- The host should read stdout continuously on a dedicated task.
- The sidecar bounds output by `maxOutputChars` and rejects oversized prompts.

## 11. Security

- stdout is protocol only; stderr is logs.
- No tokens, keys or `.env` values are logged or sent in events.
- `ask` uses `AiPolicy.ReadOnly`: no tools, file edits, shell commands or network access are granted by default.
- The working directory is a hint, not a sandbox. A host that needs isolation must enforce it.
- Installation requires `confirm:true`; sign-in is never automated.
- The sidecar inherits the host process environment. Do not put secrets in `metadata`.
- The host should not expose the sidecar’s stdin/stdout to untrusted local processes.

## 12. A minimal Rust client

```rust
use serde_json::{json, Value};
use std::io::{BufRead, BufReader, Write};
use std::process::{Command, Stdio};

let mut child = Command::new("hakiri")
    .arg("--stdio")
    .stdin(Stdio::piped())
    .stdout(Stdio::piped())
    .stderr(Stdio::inherit())
    .spawn()?;

let mut stdin = child.stdin.take().unwrap();
let mut stdout = BufReader::new(child.stdout.take().unwrap());

let mut next_id = 1;
let mut call = |method: &str, params: Value| -> std::io::Result<Value> {
    let id = next_id;
    next_id += 1;
    writeln!(stdin, "{}", json!({"jsonrpc":"2.0","id":id,"method":method,"params":params}))?;
    stdin.flush()?;
    loop {
        let mut line = String::new();
        stdout.read_line(&mut line)?;
        let message: Value = serde_json::from_str(&line)?;
        if message.get("id") == Some(&json!(id)) {
            return Ok(message);
        }
        // otherwise it is an event; route it to the UI
    }
};

let hello = call("hello", json!({"protocolVersion":"1.0"}))?;
let setup = call("setup", json!({}))?;
let ask = call("ask", json!({"prompt":"Explain this app","stream":false}))?;

call("shutdown", json!({}))?;
let _ = child.wait();
```

Production clients should:

- read stdout on a dedicated task
- keep a map of pending request IDs
- route events by `requestId`
- restart with backoff on crash
- send `shutdown` on exit
- log stderr separately

## 13. Testing checklist

- [ ] handshake and version mismatch
- [ ] malformed line
- [ ] unknown method
- [ ] duplicate request id
- [ ] concurrent asks
- [ ] cancellation
- [ ] slow consumer/backpressure
- [ ] stdout contains only protocol
- [ ] no secrets in logs or events
- [ ] process death and restart
- [ ] `install` without `confirm`
- [ ] `install` with a non-runnable step

## 14. Keeping this document current

`Hakiri.Sidecar/SidecarProtocol.cs` is the source of truth for the protocol version, method names and event names.
A test reads this document and fails if any of them is missing or the version disagrees.

When changing the protocol:

1. Update `SidecarProtocol`.
2. Update this document.
3. Update the Rust example.
4. Run `dotnet test`.
