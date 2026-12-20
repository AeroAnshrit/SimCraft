use serde_json::{Value, json};
use std::{
    io::Write,
    process::{Command, Stdio},
};

fn exchange(params: Value) -> Value {
    call("couette", params)
}
fn call(name: &str, params: Value) -> Value {
    let mut child = Command::new(env!("CARGO_BIN_EXE_simcraft"))
        .arg("mcp")
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .spawn()
        .unwrap();
    let mut input = child.stdin.take().unwrap();
    for request in [
        json!({"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"integration","version":"1"}}}),
        json!({"jsonrpc":"2.0","method":"notifications/initialized"}),
        json!({"jsonrpc":"2.0","id":2,"method":"tools/list"}),
        json!({"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":name,"arguments":params}}),
    ] {
        writeln!(input, "{request}").unwrap();
    }
    drop(input);
    let out = child.wait_with_output().unwrap();
    assert!(out.status.success());
    let replies: Vec<Value> = String::from_utf8(out.stdout)
        .unwrap()
        .lines()
        .map(|l| serde_json::from_str(l).unwrap())
        .collect();
    assert_eq!(replies[0]["result"]["serverInfo"]["name"], "simcraft");
    assert_eq!(replies[1]["result"]["tools"].as_array().unwrap().len(), 3);
    replies[2].clone()
}
#[test]
fn rejects_high_re() {
    let r = exchange(json!({"speed":1,"nu":0.000001}));
    assert_eq!(r["result"]["isError"], true, "{r}");
}
#[test]
fn rejects_extra_parameters() {
    let r = exchange(json!({"command":"foo"}));
    assert!(
        r["result"]["isError"] == true || r["error"].is_object(),
        "{r}"
    );
}
#[test]
#[ignore = "requires OpenFOAM v2406"]
fn benchmark() {
    let r = exchange(json!({"rows":64,"speed":0.2}));
    println!("{r}");
    let report: Value =
        serde_json::from_str(r["result"]["content"][0]["text"].as_str().unwrap()).unwrap();
    assert_eq!(report["passed"], true);
    assert_eq!(report["cells"], 256);
    assert_eq!(report["re"], 20.0);
}
#[test]
fn pipe_settings_are_bounded() {
    for params in [
        json!({"inlet":0.0}),
        json!({"viscosity":0.0}),
        json!({"axial":999999}),
    ] {
        let r = call("pipe", params);
        assert!(
            r["result"]["isError"] == true || r["error"].is_object(),
            "{r}"
        );
    }
}
#[test]
#[ignore = "requires OpenFOAM v2406"]
fn pipe_profile() {
    let r = call("pipe", json!({}));
    let data: Value =
        serde_json::from_str(r["result"]["content"][0]["text"].as_str().unwrap()).unwrap();
    assert_eq!(data["passed"], true);
    assert_eq!(data["cells"], 2000);
    assert!(data["profile_difference"].as_f64().unwrap() < 0.01);
}
