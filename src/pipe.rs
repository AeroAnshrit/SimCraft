use super::*;

pub fn solve(root: &Path, args: &Value) -> Result<Value> {
    let mut params = json!({"kind":"pipe","length":100,"radius":10,"axial":100,"radial":20,"inlet":0.0005,"viscosity":1e-6,"inletFactor":1,"outletFactor":1,"wallFactor":1});
    for (key, value) in args.as_object().ok_or("expected pipe settings")? {
        if params.get(key).is_none() || key == "kind" {
            return Err("unknown pipe setting".into());
        }
        params[key] = value.clone();
    }
    let u = params["inlet"].as_f64().ok_or("invalid inlet")?;
    let nu = params["viscosity"].as_f64().ok_or("invalid viscosity")?;
    let r = params["radius"].as_f64().ok_or("invalid radius")?;
    let re = 0.002 * r * u / nu;
    if !(1e-6..=1.).contains(&u) || !(1e-8..=0.01).contains(&nu) || !(0.01..=2000.).contains(&re) {
        return Err(
            "Require inlet 1e-6..1 m/s, viscosity 1e-8..0.01 m2/s and Re 0.01..2000".into(),
        );
    }
    let mesh = mesh::generate(root, &params)?;
    let dir = Path::new(mesh["case_dir"].as_str().ok_or("missing case")?);
    let write = |file: &str, class: &str, body: &str| -> io::Result<()> {
        let name = file.rsplit('/').next().unwrap_or(file);
        fs::write(
            dir.join(file),
            format!(
                "FoamFile\n{{ version 2.0; format ascii; class {class}; object {name}; }}\n{body}\n"
            ),
        )
    };
    let sides = "front { type wedge; } back { type wedge; } axis { type empty; }";
    write(
        "0/U",
        "volVectorField",
        &format!(
            "dimensions [0 1 -1 0 0 0 0];
internalField uniform ({u} 0 0);
boundaryField {{ {sides}
inlet {{ type fixedValue; value uniform ({u} 0 0); }}
outlet {{ type zeroGradient; }}
wall {{ type noSlip; }} }}"
        ),
    )?;
    write(
        "0/p",
        "volScalarField",
        &format!(
            "dimensions [0 2 -2 0 0 0 0];
internalField uniform 0;
boundaryField {{ {sides}
inlet {{ type zeroGradient; }}
outlet {{ type fixedValue; value uniform 0; }}
wall {{ type zeroGradient; }} }}"
        ),
    )?;
    write(
        "constant/transportProperties",
        "dictionary",
        &format!("transportModel Newtonian;\nnu [0 2 -1 0 0 0 0] {nu};"),
    )?;
    write(
        "constant/turbulenceProperties",
        "dictionary",
        "simulationType laminar;",
    )?;
    write(
        "system/controlDict",
        "dictionary",
        "application simpleFoam;
startFrom startTime; startTime 0; stopAt endTime; endTime 1500;
deltaT 1; writeControl timeStep; writeInterval 1500; writeFormat ascii;
writePrecision 12; runTimeModifiable false;",
    )?;
    write("system/fvSchemes","dictionary","ddtSchemes { default steadyState; }
gradSchemes { default Gauss linear; }
divSchemes { default none; div(phi,U) bounded Gauss linearUpwind grad(U); div((nuEff*dev2(T(grad(U))))) Gauss linear; }
laplacianSchemes { default Gauss linear corrected; }
interpolationSchemes { default linear; }
snGradSchemes { default corrected; }
wallDist { method meshWave; }")?;
    write(
        "system/fvSolution",
        "dictionary",
        r#"solvers {
p { solver GAMG; tolerance 1e-10; relTol 0.01; smoother GaussSeidel; }
U { solver smoothSolver; smoother symGaussSeidel; tolerance 1e-11; relTol 0.01; }
}
SIMPLE { nNonOrthogonalCorrectors 0; residualControl { p 1e-6; U 1e-6; } }
relaxationFactors { fields { p 0.3; } equations { U 0.7; } }"#,
    )?;
    foam(dir, "pipe")?;
    let log = fs::read_to_string(dir.join("solve.log"))?;
    let converged = log.contains("solution converged");
    let iteration = log
        .lines()
        .rev()
        .find_map(|s| s.strip_prefix("Time = ")?.trim().parse::<usize>().ok())
        .ok_or("no solver time")?;
    let field = fs::read_to_string(dir.join(iteration.to_string()).join("U"))?;
    let internal = field
        .split_once("internalField")
        .and_then(|(_, s)| s.split_once(';'))
        .ok_or("missing field")?
        .0;
    let ux = internal
        .lines()
        .map(str::trim)
        .filter(|s| s.starts_with('(') && s.ends_with(')'))
        .map(|s| {
            s[1..s.len() - 1]
                .split_whitespace()
                .next()
                .ok_or("empty vector")?
                .parse::<f64>()
                .map_err(|_| "bad vector")
        })
        .collect::<std::result::Result<Vec<_>, _>>()?;
    let n = mesh["axial"].as_u64().ok_or("bad mesh")? as usize;
    let m = mesh["radial"].as_u64().ok_or("bad mesh")? as usize;
    if ux.len() != n * m || ux.iter().any(|x| !x.is_finite()) {
        return Err("invalid velocity field".into());
    }
    // Single block: axial index varies fastest. Integrate each annulus by its area.
    let mut csv = String::from("radius_m,outlet_ux_m_s,developed_ux_m_s\n");
    let grid = sizing::grid(
        params["radial"].as_u64().ok_or("radial")? as usize,
        &params,
        "axis",
        "wallFactor",
    )?;
    let mut mean = 0.;
    let mut err = 0f64;
    for j in 0..m {
        let (a, b) = (grid.edges[j], grid.edges[j + 1]);
        let t = (a + b) / 2.;
        let v = ux[(j + 1) * n - 1];
        let reference = 2. * u * (1. - t * t);
        mean += v * (b * b - a * a);
        err = err.max((v - reference).abs() / (2. * u));
        csv.push_str(&format!("{},{v},{reference}\n", t * r / 1000.));
    }
    fs::write(dir.join("profile.csv"), csv)?;
    let imbalance = (mean / u - 1.).abs();
    let result = json!({"case":"pipe","case_dir":dir,"inputs":params,"solver":"simpleFoam","iterations":iteration,"converged":converged,"re":re,"cells":n*m,"outlet_mean":mean,"near_axis":ux[n-1],"developed_peak":2.*u,"profile_difference":err,"flow_imbalance":imbalance,"passed":converged&&imbalance<0.01});
    fs::write(
        dir.join("report.json"),
        serde_json::to_string_pretty(&result)?,
    )?;
    Ok(result)
}
