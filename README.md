# SimCraft

An MIT-licensed CFD workbench with a Rust engine, an MCP server for Codex and a Windows desktop interface. The first supported case is transient laminar Couette flow between parallel plates.

![SimCraft geometry panel](gui/workbench.png)

## SolidCraft and schematic controls

Click **Geometry** in either schematic card or the toolbox to open [SolidCraft](https://github.com/tangency-labs/solidcraft) or bring its window forward. Install SolidCraft separately for CAD editing. The default Couette benchmark uses a built-in channel. A separate pipe workflow reads real cylindrical fluid geometry from SolidCraft.

### Pipe meshing

1. Use **Tools → Pipe example** to copy the supplied 100 mm long, 20 mm diameter design to Geometry/Pipe.sc. Click Geometry to edit that copy. Alternatively choose **Link .sc file** once for your own local design. New saves in Geometry are detected while no file is linked. After launching CAD the workbench also checks SolidCraft's recent file list for new saves. If that list is unavailable use the file picker.
2. Save the linked file in SolidCraft. The workbench polls once per second and calls solidcraft-cli export-snapshot. New saves clear the mesh check. Save As to a new path may require relinking. Install SolidCraft under Program Files/SolidCraft. Projects store the absolute CAD path, so keep that file with your project.
3. Click **Mesh** or right-click **Mesh → Edit mesh**. Set axial and radial divisions and click **Generate Mesh**. The grid is a uniform axial–radial preview. Statistics come from blockMesh and checkMesh in a new runs/mesh-* directory. Inspect the actual cells in ParaView with case.foam. Mesh files and Check log open the generated artifacts.
4. Only a single closed, straight cylindrical fluid volume with planar end caps is supported. A hollow pipe wall, assembly, sketch or elbow is rejected. The engine aligns the cylinder with X and models a 5° wedge with one circumferential cell. Boundary patches are inlet, outlet, wall, axis, front and back. This stage verifies the mesh only. No inlet speed or water properties are applied yet.

![Meshing window](gui/meshing.png)

Run SimCraftWorkbench.exe --pipe --mesh to open the example and generate a mesh. Run SimCraftWorkbench.exe --test PREFIX --mesh with a writable output prefix to test automatic CAD import, generation and invalidation after a 125 mm edit. The Rust CLI also accepts mesh followed by a JSON argument such as `{"kind":"pipe","length":100,"radius":10,"axial":100,"radial":20}` with dimensions in mm.

Right-click Geometry to remove the channel or right-click another cell to remove the entire linked flow system. Delete selection and the Delete key also work outside text fields. Restore system brings the components back. Removing components blocks calculations and leaves project files, CAD files and solver runs intact.

## Windows desktop
Run SimCraftWorkbench.exe from this folder with bin/simcraft.exe alongside it in bin. The desktop application uses WPF on .NET Framework 4.8 and calls the Rust CLI. Keep the folder writable. OpenFOAM requirements are below.

For Couette flow, choose Mesh to change rows, then Setup for wall speed and kinematic viscosity. Apply commits the edits. Update Project runs the solver and opens Results. Green checks on input cells mean configured or verified. Actual mesh generation and verification happen during Update Project. Save as stores inputs and schematic state. Recheck the mesh after reopening. Save before closing or switching cases. Latest result loads the most recent report from runs.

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
