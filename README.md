# SimCraft

An MIT-licensed CFD workbench with a Rust engine, an MCP server for Codex and a Windows desktop interface. The first supported case is transient laminar Couette flow between parallel plates.

![SimCraft geometry panel](gui/workbench.png)

## SolidCraft and schematic controls

Click **Geometry** in either schematic card or the toolbox to open [SolidCraft](https://github.com/tangency-labs/solidcraft) or bring its window forward. Install SolidCraft separately for CAD editing. The workbench does not yet import CAD models into OpenFOAM. The benchmark always uses its built-in channel.

Right-click Geometry to remove the channel or right-click another cell to remove the entire linked flow system. Delete selection and the Delete key also work outside text fields. Restore system brings the components back. Removing components blocks calculations and leaves project files, CAD files and solver runs intact.

## Windows desktop
Run SimCraftWorkbench.exe from this folder with bin/simcraft.exe alongside it in bin. The desktop application uses WPF on .NET Framework 4.8 and calls the Rust CLI. Keep the folder writable. OpenFOAM requirements are below.

Choose Mesh to change rows, then Setup for wall speed and kinematic viscosity. Apply commits the edits. Update Project runs the solver and opens Results. The linked schematic represents one fixed channel workflow. Green checks on input cells mean configured. Actual mesh generation and verification happen during Update Project. Save as stores the inputs and schematic state. Save before closing or switching cases. Latest result loads the most recent report from runs.

To build on Windows, run these commands from the repository in PowerShell.

    cargo build --locked --release
    New-Item -ItemType Directory -Force bin
    Copy-Item target/release/simcraft.exe bin/ -Force
    ./gui/build.ps1

For an integration test run the executable with arguments --test and a writable output prefix. This creates a real 24-row case, checks the result and invalidation, and writes two PNGs and a text status file. Append --cad to also test opening the external editor.

## Rust CLI and MCP

Headless Rust driver for OpenFOAM v2406. The CLI and Codex MCP tools share one implementation.
This version runs a two-dimensional laminar startup Couette benchmark. It has no CAD import, arbitrary case execution, turbulence, structural analysis or support for other geometries.

## Run locally

Use Rust 1.90+ and OpenCFD OpenFOAM v2406 installed under /usr/lib/openfoam/openfoam2406 on Linux or in a WSL2 distribution named Ubuntu on Windows. Use a local drive mounted in WSL. The runtime needs Bash, GNU timeout, blockMesh, checkMesh and icoFoam. No solver is bundled.

    cargo build --release --locked
    cargo run --release -- doctor
    cargo run --release -- couette

For Bash, pass optional JSON as a single argument.

    ./target/release/simcraft couette '{"rows":64,"speed":0.2,"nu":0.0001}'

## Connect to Codex

In PowerShell from the repo root, after building, register once. Keep the executable and runs directory at stable paths.

    New-Item -ItemType Directory -Force bin
    Copy-Item target/release/simcraft.exe bin/ -Force
    codex mcp add simcraft -- "$PWD\bin\simcraft.exe" mcp "$PWD\runs"
    codex mcp get simcraft

On Linux use `codex mcp add simcraft -- "$PWD/target/release/simcraft" mcp "$PWD/runs"`.
Start a new Codex session and ask “Use SimCraft doctor, then run couette with 32 rows and report the maximum velocity error and case directory.” Remove with `codex mcp remove simcraft`.

## Verification

The fluid starts at rest in a 10 mm gap with periodic ends. The top wall starts moving at constant speed. The lower wall stays fixed. Inputs are rows (8–64, default 32), speed (0.001–1 m/s, default 0.1) and nu (kinematic viscosity 1e-6–0.001 m²/s, default 0.0001). Re = speed × gap / nu must be at most 100.

The structured mesh has four columns and one empty depth layer. The run ends at dimensionless time nu × t / gap² = 0.2. At least 200 Euler steps keep the cell diffusion number at or below 0.8. The reference is the Fourier solution at normalized height y.

    u / speed = y + sum over k=1..12 of
        2 (-1)^k sin(k pi y) exp(-0.2 (k pi)^2) / (k pi)

The benchmark passes if checkMesh reports success, icoFoam finishes, and the maximum cell velocity vector error divided by wall speed is at most 0.005. This project threshold only checks this benchmark. It does not establish accuracy for engineering designs.

Each invocation creates a fresh folder under runs. Open case.foam in ParaView or inspect profile.csv and report.json. Mesh, check and solver logs remain available on failure. The solver script has a 45 second timeout. Runs are synchronous and retained until manually removed.

## Contribute

Read [CONTRIBUTING.md](CONTRIBUTING.md). SimCraft is MIT licensed. See [NOTICE](NOTICE) for SolidCraft provenance and the separate external solver.
