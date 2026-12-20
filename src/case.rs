use std::{fs, io, path::Path};
pub fn generate(dir: &Path, grid: &crate::sizing::Grid, speed: f64, nu: f64) -> io::Result<()> {
    let n = grid.count;
    let grade = &grid.spec;
    for folder in ["0", "system", "constant"] {
        fs::create_dir(dir.join(folder))?;
    }
    let write = |file: &str, class: &str, body: &str| {
        let name = file.rsplit('/').next().unwrap_or(file);
        fs::write(
            dir.join(file),
            format!(
                "FoamFile\n{{ version 2.0; format ascii; class {class}; object {name}; }}\n{body}\n"
            ),
        )
    };
    let dict = |name: &str, body: &str| write(&format!("system/{name}"), "dictionary", body);
    dict(
        "blockMeshDict",
        &format!(
            r#"
scale 0.01;
vertices ((0 0 0)(1 0 0)(1 1 0)(0 1 0)(0 0 0.1)(1 0 0.1)(1 1 0.1)(0 1 0.1));
blocks (hex (0 1 2 3 4 5 6 7) (4 {n} 1) simpleGrading (1 {grade} 1));
boundary (
left {{ type cyclic; neighbourPatch right; faces ((0 4 7 3)); }}
right {{ type cyclic; neighbourPatch left; faces ((1 2 6 5)); }}
top {{ type wall; faces ((3 7 6 2)); }}
bottom {{ type wall; faces ((0 1 5 4)); }}
sides {{ type empty; faces ((0 3 2 1)(4 5 6 7)); }}
);"#
        ),
    )?;
    let periodic = "left { type cyclic; } right { type cyclic; } sides { type empty; }";
    write(
        "0/U",
        "volVectorField",
        &format!(
            "dimensions [0 1 -1 0 0 0 0];
internalField uniform (0 0 0);
boundaryField {{ {periodic}
top {{ type fixedValue; value uniform ({speed} 0 0); }}
bottom {{ type fixedValue; value uniform (0 0 0); }} }}"
        ),
    )?;
    write(
        "0/p",
        "volScalarField",
        &format!(
            "dimensions [0 2 -2 0 0 0 0];
internalField uniform 0;
boundaryField {{ {periodic}
top {{ type zeroGradient; }} bottom {{ type zeroGradient; }} }}"
        ),
    )?;
    write(
        "constant/transportProperties",
        "dictionary",
        &format!("nu [0 2 -1 0 0 0 0] {nu};"),
    )?;
    let steps = steps(grid.equivalent);
    let dt = 2e-5 / (nu * steps as f64);
    dict(
        "controlDict",
        &format!(
            "application icoFoam;
startFrom startTime;
startTime 0;
stopAt endTime;
endTime {};
deltaT {dt};
writeControl timeStep;
writeInterval {steps};
writeFormat ascii;
writePrecision 12;
timePrecision 12;
runTimeModifiable false;",
            2e-5 / nu
        ),
    )?;
    dict(
        "fvSchemes",
        "ddtSchemes { default Euler; }
gradSchemes { default Gauss linear; }
divSchemes { default none; div(phi,U) Gauss linear; }
laplacianSchemes { default Gauss linear corrected; }
interpolationSchemes { default linear; }
snGradSchemes { default corrected; }",
    )?;
    dict(
        "fvSolution",
        "solvers {
p { solver PCG; preconditioner DIC; tolerance 1e-10; relTol 0; }
pFinal { $p; relTol 0; }
U { solver smoothSolver; smoother symGaussSeidel; tolerance 1e-11; relTol 0; }
}
PISO { nCorrectors 2; nNonOrthogonalCorrectors 0; pRefCell 0; pRefValue 0; }",
    )?;
    fs::write(dir.join("case.foam"), "")
}

// Bound the cell diffusion number to 0.8 as the mesh is refined.
pub fn steps(n: usize) -> usize {
    200.max((n * n).div_ceil(4))
}
