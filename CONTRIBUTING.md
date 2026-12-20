# Contributing

Open a small change with a description, test and expected results. Keep the CLI and MCP using the same engine. Accept typed parameters only. Never interpolate user commands into the solver script.

    cargo fmt --check
    cargo clippy --all-targets -- -D warnings
    cargo test
    cargo test --release --test mcp -- --include-ignored --nocapture

The last command requires OpenFOAM v2406. Include solver version, mesh size, time step, physical units and a reference solution for any new benchmark. Explain tolerance choices and report failed runs. Keep generated cases and binaries out of Git.

Keep upstream code in vendor unchanged and record its revision and license in NOTICE. Submit original contributions under MIT.
