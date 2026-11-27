use serde_json::{json, Value};
use std::io::{BufRead, BufReader, Write};
use std::process::{Child, ChildStdin, ChildStdout, Command, Stdio};

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut client = Client::start()?;

    let hello = client.request("hello", json!({ "protocolVersion": "1.0" }))?;
    println!("protocol: {}", hello["result"]["protocolVersion"]);

    let setup = client.request("setup", json!({}))?;
    println!("setup: {}", setup["result"]["summary"]);

    let answer = client.request(
        "ask",
        json!({
            "prompt": "Explain what this project does.",
            "stream": false
        }),
    )?;

    if let Some(text) = answer["result"]["text"].as_str() {
        println!("answer:\n{text}");
    } else {
        eprintln!("ask failed: {answer}");
    }

    client.request("shutdown", json!({}))?;
    client.wait()?;
    Ok(())
}

struct Client {
    child: Child,
    stdin: ChildStdin,
    stdout: BufReader<ChildStdout>,
    next_id: u64,
}

impl Client {
    fn start() -> Result<Self, Box<dyn std::error::Error>> {
        let bin = std::env::var("HAKIRI_BIN").unwrap_or_else(|_| "hakiri".to_string());
        let mut child = Command::new(bin)
            .arg("--stdio")
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::inherit())
            .spawn()?;

        let stdin = child.stdin.take().ok_or("no stdin")?;
        let stdout = BufReader::new(child.stdout.take().ok_or("no stdout")?);
        Ok(Self { child, stdin, stdout, next_id: 1 })
    }

    /// Send a request and wait for its response, routing any events to stderr.
    fn request(&mut self, method: &str, params: Value) -> Result<Value, Box<dyn std::error::Error>> {
        let id = self.next_id;
        self.next_id += 1;

        let request = json!({
            "jsonrpc": "2.0",
            "id": id,
            "method": method,
            "params": params
        });
        writeln!(self.stdin, "{}", request)?;
        self.stdin.flush()?;

        loop {
            let mut line = String::new();
            if self.stdout.read_line(&mut line)? == 0 {
                return Err("the sidecar closed stdout".into());
            }
            let message: Value = serde_json::from_str(line.trim())?;

            if message.get("id") == Some(&json!(id)) {
                if let Some(error) = message.get("error") {
                    return Err(format!("{method} failed: {error}").into());
                }
                return Ok(message);
            }

            if message.get("method") == Some(&json!("event")) {
                let event = &message["params"]["event"];
                let data = &message["params"]["data"];
                eprintln!("event {event}: {data}");
            }
        }
    }

    fn wait(&mut self) -> Result<(), Box<dyn std::error::Error>> {
        self.child.wait()?;
        Ok(())
    }
}
