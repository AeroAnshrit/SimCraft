use super::*;

fn integer(args: &Value, key: &str, min: u64, max: u64) -> Result<usize> {
    args[key]
        .as_u64()
        .filter(|v| (min..=max).contains(v))
        .map(|v| v as usize)
        .ok_or_else(|| format!("{key} must be an integer in {min}..{max}").into())
}
fn dimension(args: &Value, key: &str) -> Result<f64> {
    args[key]
        .as_f64()
        .filter(|v| (0.01..=100000.).contains(v))
        .ok_or_else(|| format!("invalid {key} in mm").into())
}
fn wedge(l: f64, r: f64, x: &sizing::Grid, ygrid: &sizing::Grid) -> String {
    let (n, m, gx, gy) = (x.count, ygrid.count, &x.spec, &ygrid.spec);
    let a = 2.5_f64.to_radians();
    let (y, z) = (r * a.cos(), r * a.sin());
    format!(
        "FoamFile\n{{ version 2.0; format ascii; class dictionary; object blockMeshDict; }}
scale 0.001;
vertices ((0 0 0)({l} 0 0)({l} {y} -{z})(0 {y} -{z})({l} {y} {z})(0 {y} {z}));
blocks (hex (0 1 2 3 0 1 4 5) ({n} {m} 1) simpleGrading ({gx} {gy} 1));
boundary (
inlet {{ type patch; faces ((0 0 5 3)); }}
outlet {{ type patch; faces ((1 2 4 1)); }}
wall {{ type wall; faces ((3 5 4 2)); }}
axis {{ type empty; faces ((0 1 1 0)); }}
front {{ type wedge; faces ((0 3 2 1)); }}
back {{ type wedge; faces ((0 1 4 5)); }}
);"
    )
}
pub fn generate(root: &Path, args: &Value) -> Result<Value> {
    let pipe = match args["kind"].as_str() {
        Some("pipe") => true,
        Some("channel") => false,
        _ => return Err("unknown domain".into()),
    };
    let (n, m, l, r) = if pipe {
        (
            integer(args, "axial", 4, 500)?,
            integer(args, "radial", 3, 128)?,
            dimension(args, "length")?,
            dimension(args, "radius")?,
        )
    } else {
        (4, integer(args, "radial", 8, 64)?, 10., 10.)
    };
    let x = sizing::grid(n, args, "inletFactor", "outletFactor")?;
    let y = if pipe {
        sizing::grid(m, args, "axis", "wallFactor")?
    } else {
        sizing::grid(m, args, "bottom", "top")?
    };
    let (n, m) = (x.count, y.count);
    let dir = root.join(format!(
        "mesh-{}",
        SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos()
    ));
    fs::create_dir(&dir)?;
    case::generate(&dir, &y, 0.1, 0.0001)?;
    if pipe {
        fs::write(dir.join("system/blockMeshDict"), wedge(l, r, &x, &y))?;
        for file in ["0/U", "0/p", "constant/transportProperties"] {
            fs::remove_file(dir.join(file))?;
        }
    }
    fs::write(
        dir.join("mesh-input.json"),
        serde_json::to_string_pretty(args)?,
    )?;
    foam(&dir, "mesh")?;
    let log = fs::read_to_string(dir.join("check.log"))?;
    let stat = |label: &str| {
        log.lines().find_map(|line| {
            line.trim()
                .strip_prefix(label)?
                .split_whitespace()
                .next()?
                .parse::<usize>()
                .ok()
        })
    };
    let cells = stat("cells:").ok_or("missing cell count")?;
    let points = stat("points:").ok_or("missing point count")?;
    if cells != n * m
        || !log.contains("Mesh OK.")
        || !dir.join("constant/polyMesh/points").is_file()
    {
        return Err("mesh verification failed".into());
    }
    let data = json!({"case_dir":dir,"cells":cells,"points":points,"faces":stat("faces:"),"length_mm":l,"height_mm":r,"mesh_ok":true,"axial":n,"radial":m});
    fs::write(dir.join("mesh.json"), serde_json::to_string_pretty(&data)?)?;
    Ok(data)
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn rejects_invalid_counts() {
        assert!(integer(&json!({"axial":500000}), "axial", 4, 500).is_err());
        assert!(dimension(&json!({"radius":-2}), "radius").is_err());
    }
}
