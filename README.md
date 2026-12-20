# SimCraft • Windows x64

[Download the full portable release](https://github.com/AeroAnshrit/SimCraft/releases/latest/download/SimCraft-Windows-x64.zip) · [Releases and checksums](https://github.com/AeroAnshrit/SimCraft/releases/latest)

SimCraft is a Windows CFD workbench with a Rust engine and OpenFOAM. The full ZIP includes the Windows applications SolidCraft 0.68.0 and ParaView 6.2.0 in the apps folder. They open in separate windows. The small SimCraft-Core.zip uses existing installations. GitHub's source archive requires compilation.

## First run

1. Extract the full ZIP to a short, writable local path such as `C:\CFD`. Keep the entire SimCraft folder together. Use a Windows drive accessible from Ubuntu. Allow several GB of free space for the applications and solver runs.
2. Open PowerShell as Administrator. Follow [Microsoft's WSL instructions](https://learn.microsoft.com/windows/wsl/install). If `wsl -l -v` already shows a version 2 distribution named Ubuntu, skip installation. Otherwise run `wsl --install -d Ubuntu`, restart Windows if requested, then open Ubuntu once to create your Linux username and password. Use `wsl --set-version Ubuntu 2` if needed. The name must be Ubuntu, including when another distro is already installed.
3. In normal PowerShell, open the extracted folder containing SimCraftWorkbench.exe. Run the following commands. The setup script uses Ubuntu sudo, adds the [OpenCFD package repository](https://dl.openfoam.com/add-debian-repo.sh) if v2406 is absent, installs openfoam2406-default and checks five executables. Review the script before granting sudo. Use x86-64 Ubuntu with available OpenCFD packages. The tested system runs Ubuntu 26.04 on WSL 2.

    ```powershell
    Set-Location C:\CFD\SimCraft
    wsl -d Ubuntu -- bash ./setup-ubuntu.sh
    .\bin\simcraft.exe doctor
    .\SimCraftWorkbench.exe --pipe
    ```

4. On later runs double-click **SimCraftWorkbench.exe**. Choose **Tools → Pipe example** for water flow, or **Link .sc / .stl** for your own design. If the doctor fails, check the distro name and `/usr/lib/openfoam/openfoam2406/etc/bashrc`. If a bundled app is missing, check the ZIP checksum and extract again. SimCraft can also use a standard Program Files SolidCraft installation or an installed ParaView with Python.

## Instructions for an AI installing SimCraft

Use the repository AeroAnshrit/SimCraft on GitHub. Download SimCraft-Windows-x64.zip and SHA256SUMS.txt from the same release. Use PowerShell or GitHub CLI, verify the archive before extracting and use a fresh destination. Never overwrite a user's projects. Here is an example for a new computer with GitHub CLI and PowerShell.

```powershell
$ErrorActionPreference = 'Stop'
$dest = Join-Path $env:LOCALAPPDATA 'SimCraftPortable'
if (Test-Path $dest) { throw 'Choose a fresh directory.' }
New-Item -ItemType Directory -Path $dest | Out-Null
Set-Location $dest
gh release download -R AeroAnshrit/SimCraft -p SimCraft-Windows-x64.zip -p SHA256SUMS.txt
$line = Get-Content SHA256SUMS.txt | Where-Object { $_ -match '  SimCraft-Windows-x64\.zip$' }
if (!$line -or (Get-FileHash SimCraft-Windows-x64.zip).Hash -ne ($line -split ' ')[0]) { throw 'Checksum mismatch' }
tar.exe -xf SimCraft-Windows-x64.zip
if ($LASTEXITCODE) { throw 'Extraction failed' }
Set-Location SimCraft
wsl -l -v
```

Complete the Ubuntu steps above with the user if necessary. Let them handle passwords and reboots. From this directory run `.\bin\simcraft.exe doctor`, then `.\bin\simcraft.exe pipe`. Check the exit code and report.json. Launch `.\SimCraftWorkbench.exe --latest --view` to open the result and ParaView. Do not claim a successful simulation on the basis of the window opening. No AI account is needed for the desktop application.

## Mesh controls

![Boundary refinement and live solver output](gui/meshing.png)

* Click **Mesh** or right-click **Edit mesh**. Set base divisions directly or use Finer / Coarser. Select 1×, 2× or 3× for each boundary band and press **Update mesh**. Each outer band covers approximately one quarter of the base grid. Only the selected bands gain subdivisions. The next solve regenerates the same sizing.
* The default Couette channel has periodic ends and separate top and bottom wall refinement. A straight pipe has separate inlet, outlet and wall controls. Scroll the properties pane for statistics.
* The read-only terminal at the bottom shows live blockMesh, snappyHexMesh where applicable, and checkMesh output. Copy, clear or collapse it. Full logs remain in runs.

## Internal fluid volume and named STL

![Named patches and fluid point](gui/internal.png)

Launch `.\SimCraftWorkbench.exe --fluid` or link examples/dual-inlet.stl. The box contains a solid obstruction. The yellow dot selects the connected passage to keep. Click **Auto point** or edit XYZ in millimetres and click **Check XYZ**. Change individual patch levels and press **Update mesh**. Levels 1, 2 and 3 target 2, 4 and 8 cells per background edge at that patch. Inspect the generated mesh with ParaView.

* For straight hollow tubes such as examples/hollow.sc, SimCraft extracts the inner cylinder, reverses the wetted normals and caps both ends. A filled cylinder is treated as the fluid volume. Use Internal STL mesh for the full 3D route or the standard Mesh button for a filled cylinder's axisymmetric model.
* For other shapes supply the **closed fluid boundary**, not a material body. Use millimetre ASCII STL with one solid block per patch, matching oriented edges and planar caps over openings. Names are inlet, outlet, wall or mini_wall, optionally followed by an underscore and digits. Internal obstacles need reversed winding relative to the exterior shell. Binary STL, automatic cavity extraction from arbitrary solids and branched 3D flow solving are outside this release.
* The editor checks a candidate with three ray directions. It rejects open surfaces, missing patches, an exposed outside boundary, multiple connected regions and mesh volume differences over 5%. These checks do not prove geometric fidelity. Inspect narrow passages and refine as needed. Preview projections are sampled. ParaView shows actual cells.
* The combined fluid-mm.stl uses mm. The per-patch files under constant/triSurface use metres. 3D patch settings apply to the active editor session. Keep the generated case to preserve the STL and dictionaries. The built-in flow solvers are for the channel and straight axisymmetric pipe.



## SolidCraft and schematic controls

Click **Geometry** in either schematic card or the toolbox to open [SolidCraft](https://github.com/tangency-labs/solidcraft) or bring its window forward. Install SolidCraft separately for CAD editing. The default Couette benchmark uses a built-in channel. A separate pipe workflow reads real cylindrical fluid geometry from SolidCraft.

### Pipe meshing

1. Use **Tools → Pipe example** to copy the supplied 100 mm long, 20 mm diameter design to Geometry/Pipe.sc. Click Geometry to edit that copy. Alternatively choose **Link .sc / .stl** once for your own local design. New saves in Geometry are detected while no file is linked. After launching CAD the workbench also checks SolidCraft's recent file list for new saves. If that list is unavailable use the file picker.
2. Save the linked file in SolidCraft. The workbench polls once per second and calls solidcraft-cli export-snapshot. New saves clear the mesh check. Save As to a new path may require relinking. Install SolidCraft under Program Files/SolidCraft. Projects store the absolute CAD path, so keep that file with your project.
3. Click **Mesh** or right-click **Mesh → Edit mesh**. Set axial and radial divisions and click **Update mesh**. The grid is a uniform axial–radial preview. Statistics come from blockMesh and checkMesh in a new runs/mesh-* directory. Inspect the actual cells in ParaView with case.foam. Mesh files and Check log open the generated artifacts.
4. Only a single closed, straight cylindrical fluid volume with planar end caps is supported. A hollow pipe wall, assembly, sketch or elbow is rejected. The engine aligns the cylinder with X and models a 5° wedge with one circumferential cell. Boundary patches are inlet, outlet, wall, axis, front and back. Mesh generation verifies the grid. Use Setup to configure the fluid.

![Meshing window](gui/meshing.png)

Run SimCraftWorkbench.exe --pipe --mesh to open the example and generate a mesh. Run SimCraftWorkbench.exe --test PREFIX --mesh with a writable output prefix to test automatic CAD import, generation and invalidation after a 125 mm edit. The Rust CLI also accepts mesh followed by a JSON argument such as `{"kind":"pipe","length":100,"radius":10,"axial":100,"radial":20}` with dimensions in mm.

Right-click Geometry to remove the channel or right-click another cell to remove the entire linked flow system. Delete selection and the Delete key also work outside text fields. Restore system brings the components back. Removing components blocks calculations and leaves project files, CAD files and solver runs intact.

## Pipe setup and solution

Use Setup to enter a uniform axial velocity and kinematic viscosity. The water preset sets ν to 1e-6 m²/s. The incompressible model uses no slip at the wall, zero outlet gauge pressure, and a zero-gradient outlet velocity. Pressure in the OpenFOAM field is kinematic pressure. Re is restricted to 0.01–2000.

Solution → Check mesh and solve regenerates the structured grid using the current divisions in a new case directory. It runs simpleFoam with SIMPLE for up to 1500 iterations. The solver check requires convergence at 1e-6 residual targets and under 1% relative inlet/outlet flow imbalance, estimated by area weighting the last axial row. The outlet chart uses last-row cell centers. The nearest-axis sample is offset from r = 0. The comparison curve is 2 Umean (1 − (r/R)²). The reported difference is the largest absolute sample discrepancy divided by 2 Umean. A developing flow may differ substantially even after convergence.

![SimCraft pipe results](gui/results.png)

## ParaView and simulation controls

Open Results → Open in ParaView to load the final velocity magnitude from case.foam. Keep gui/view.py beside the application under gui. The workbench checks the portable folder first, then searches the Windows install registry and offers a file picker if needed. ParaView 6.2 with Python support was tested. A result can be reopened with Load result → report.json. Reconnect the original CAD design to resume automatic synchronization.

Agent opens a separate control window. Offline commands include pipe example, status, setup, inlet 0.0005, viscosity 1e-6, mesh, solve, results and paraview. Mesh opens the interactive editor. Solve creates a fresh case. Changes and launches require review. The optional Codex CLI mode sends your request and numeric case summary to your configured Codex account. The app runs a separate read-only, ephemeral CLI request and accepts only one listed action or a text response. Use Locate Codex if it is absent from PATH. No user API key is saved by the workbench.

For an end-to-end desktop test, run SimCraftWorkbench.exe --test PREFIX --flow with a writable prefix and the supplied example. It runs the local commands, checks the reference difference for the default pipe, reloads the case and confirms changing viscosity invalidates the solution.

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
The doctor, couette and pipe tools are available over stdio MCP. Use a new client session after updating the server. CAD linking and ParaView launching are desktop features.

## Run locally

Use Rust 1.90+ and OpenCFD OpenFOAM v2406 installed under /usr/lib/openfoam/openfoam2406 on Linux or in a WSL2 distribution named Ubuntu on Windows. Use a local drive mounted in WSL. The runtime needs Bash, GNU timeout, blockMesh, checkMesh, simpleFoam and icoFoam. No solver is bundled.

    cargo build --release --locked
    cargo run --release -- doctor
    cargo run --release -- couette
    cargo run --release -- pipe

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

Each invocation creates a fresh folder under runs. Open case.foam in ParaView or inspect profile.csv and report.json. Mesh, check and solver logs remain available on failure. The engine allows 180 seconds for the STL or Couette run and 75 seconds per other OpenFOAM stage. Runs are synchronous and retained until manually removed.

## Contribute

Read [CONTRIBUTING.md](CONTRIBUTING.md). SimCraft is MIT licensed. See [NOTICE](NOTICE) for SolidCraft provenance and the separate external solver.

## Packaging

Build the Windows binary and engine as above. Python 3.11+ can package them with `python packaging/core.py SimCraft-Core.zip`. The portable workflow uses the official [SolidCraft portable release](https://github.com/tangency-labs/solidcraft/releases/tag/v0.68.0) and [ParaView Windows distribution](https://www.paraview.org/files/v6.2/). It preserves each distribution's own license and notice files. The SimCraft MIT license applies to SimCraft's code. The external packages retain their respective licenses.
