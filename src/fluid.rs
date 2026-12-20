//! Internal volume handoff. Source coordinates in millimetres, OpenFOAM in metres.
use super::*;
use std::collections::{BTreeMap, HashMap};
use std::fmt::Write as _;
type P = [f64; 3];
type Tri = [P; 3];
type Regions = BTreeMap<String, Vec<Tri>>;
fn sub(a: P, b: P) -> P {
    std::array::from_fn(|i| a[i] - b[i])
}
fn dot(a: P, b: P) -> f64 {
    a.iter().zip(b).map(|(x, y)| x * y).sum()
}
fn cross([x, y, z]: P, [a, b, c]: P) -> P {
    [y * c - z * b, z * a - x * c, x * b - y * a]
}
fn xyz([x, y, z]: P) -> String {
    format!("{x} {y} {z}")
}
fn point(v: &Value) -> Result<P> {
    Ok(serde_json::from_value(v.clone())?)
}
fn name(s: &str) -> Result<String> {
    let n = s.to_ascii_lowercase();
    let prefix = match n.rsplit_once('_') {
        Some((p, num)) if !num.is_empty() && num.bytes().all(|x| x.is_ascii_digit()) => p,
        _ => n.as_str(),
    };
    if n.len() > 40 || !matches!(prefix, "inlet" | "outlet" | "wall" | "mini_wall") {
        return Err(format!(
            "Unsupported patch {s}. Use inlet_1, inlet_2, outlet, wall or mini_wall."
        )
        .into());
    }
    Ok(n)
}
fn ascii(s: &str) -> Result<Regions> {
    let mut out = Regions::new();
    let mut current = None;
    let mut vertices = vec![];
    for line in s.lines() {
        let mut it = line.split_whitespace();
        match it.next() {
            Some("solid") if current.is_none() => {
                current = Some(name(it.next().ok_or("unnamed solid")?)?);
            }
            Some("vertex") if current.is_some() => {
                vertices.push([
                    it.next().ok_or("x")?.parse()?,
                    it.next().ok_or("y")?.parse()?,
                    it.next().ok_or("z")?.parse()?,
                ]);
            }
            Some("endfacet") if vertices.len() == 3 => {
                out.entry(current.clone().ok_or("missing solid")?)
                    .or_default()
                    .push([vertices[0], vertices[1], vertices[2]]);
                vertices.clear();
            }
            Some("endsolid") if current.is_some() && vertices.is_empty() => current = None,
            None | Some("outer" | "facet" | "endloop") => {}
            _ => return Err("Expected ASCII STL with named solid blocks in mm".into()),
        }
    }
    if current.is_some() {
        return Err("incomplete STL".into());
    }
    Ok(out)
}
fn cad(doc: &Value) -> Result<Regions> {
    let bodies = doc["bodies"].as_array().ok_or("missing bodies")?;
    if bodies.len() != 1 || doc["unit"] != "mm" {
        return Err("Expected one body in mm".into());
    }
    let b = &bodies[0];
    let verts: Vec<P> = serde_json::from_value(b["positions"].clone())?;
    let faces = b["faces"].as_array().ok_or("missing faces")?;
    let mut sides: Vec<_> = faces
        .iter()
        .filter(|f| f["surface"]["type"] == "cylinder")
        .collect();
    let planes: Vec<_> = faces
        .iter()
        .filter(|f| f["surface"]["type"] == "plane")
        .collect();
    if b["closed"] != true
        || planes.len() != 2
        || !(1..=2).contains(&sides.len())
        || faces.len() != 2 + sides.len()
    {
        return Err("For other shapes supply a named fluid-boundary STL.".into());
    }
    sides.sort_by(|a, b| {
        a["surface"]["radius"]
            .as_f64()
            .partial_cmp(&b["surface"]["radius"].as_f64())
            .unwrap_or(std::cmp::Ordering::Equal)
    });
    let side = &sides[0]["surface"];
    let axis = point(&side["axis"])?;
    let origin = point(&side["origin"])?;
    if sides.len() == 2 {
        let other = &sides[1]["surface"];
        let offset = cross(axis, sub(point(&other["origin"])?, origin));
        if dot(offset, offset) > 1e-10 || dot(axis, point(&other["axis"])?).abs() < 0.999999 {
            return Err("Only coaxial tubes are supported".into());
        }
    }
    let mut ends = [0.; 2];
    for (i, p) in planes.iter().enumerate() {
        if dot(point(&p["surface"]["normal"])?, axis).abs() < 0.999999 {
            return Err("Expected normal end caps".into());
        }
        ends[i] = dot(sub(point(&p["surface"]["point"])?, origin), axis);
    }
    ends.sort_by(f64::total_cmp);
    let mut result = Regions::new();
    let mut edges = HashMap::new();
    // Only the wetted cylinder is retained. Reverse a bore's material-side normals.
    for mut ids in serde_json::from_value::<Vec<[usize; 3]>>(sides[0]["triangles"].clone())? {
        if ids.iter().any(|&i| i >= verts.len()) {
            return Err("invalid vertex".into());
        }
        if sides.len() == 2 {
            ids.swap(1, 2);
        }
        result
            .entry("wall".into())
            .or_default()
            .push(ids.map(|i| verts[i]));
        for k in 0..3 {
            let (a, b) = (ids[k], ids[(k + 1) % 3]);
            if edges.remove(&(b, a)).is_none() {
                edges.insert((a, b), ());
            }
        }
    }
    for ((a, b), _) in edges {
        let p = dot(sub(verts[a], origin), axis);
        let i = ends
            .iter()
            .position(|&d| (p - d).abs() < 1e-5)
            .ok_or("non-planar opening")?;
        let center = std::array::from_fn(|k| origin[k] + axis[k] * ends[i]);
        result
            .entry(["inlet_1", "outlet"][i].into())
            .or_default()
            .push([verts[b], verts[a], center]);
    }
    Ok(result)
}
fn validate(surface: &Regions) -> Result<(P, P)> {
    for role in ["inlet", "outlet", "wall"] {
        if !surface.keys().any(|k| k.starts_with(role)) {
            return Err(format!("missing {role} patch").into());
        }
    }
    let mut counts = HashMap::new();
    let mut lo = [f64::INFINITY; 3];
    let mut hi = [f64::NEG_INFINITY; 3];
    for t in surface.values().flatten() {
        let normal = cross(sub(t[1], t[0]), sub(t[2], t[0]));
        if dot(normal, normal) < 1e-24 {
            return Err("degenerate facet".into());
        }
        for j in 0..3 {
            for i in 0..3 {
                let v = t[j][i];
                if !v.is_finite() || v.abs() > 1e6 {
                    return Err("invalid vertex coordinates".into());
                }
                lo[i] = lo[i].min(v);
                hi[i] = hi[i].max(v);
            }
            let key = |p: P| p.map(|v| (v * 1e7).round() as i64);
            let a = key(t[j]);
            let b = key(t[(j + 1) % 3]);
            let c = counts.entry((a.min(b), a.max(b))).or_insert((0, 0));
            c.0 += 1;
            c.1 += if a < b { 1 } else { -1 };
        }
    }
    if counts.values().any(|&c| c != (2, 0)) {
        return Err(
            "Leaky or inconsistently oriented surface. Cap every opening and check normals.".into(),
        );
    }
    if sub(hi, lo).iter().any(|&d| d < 0.01) {
        return Err("invalid domain size".into());
    }
    Ok((lo, hi))
}
// Three independent skew rays reject exterior points and internal obstacles.
fn clearance(p: P, regions: &Regions) -> f64 {
    let mut gap = f64::INFINITY;
    for d in [
        [1., 0.0317, 0.0561],
        [0.0197, 1., 0.0493],
        [0.0413, 0.0231, 1.],
    ] {
        let mut count = 0;
        for &[a, b, c] in regions.values().flatten() {
            let e = sub(b, a);
            let f = sub(c, a);
            let h = cross(d, f);
            let det = dot(e, h);
            if det.abs() < 1e-16 {
                continue;
            }
            let s = sub(p, a);
            let u = dot(s, h) / det;
            if !(0.0..=1.).contains(&u) {
                continue;
            }
            let q = cross(s, e);
            let v = dot(d, q) / det;
            if v < 0. || u + v > 1. {
                continue;
            }
            let t = dot(f, q) / det;
            if t > 0. {
                count += 1
            }
            gap = gap.min(t.abs());
        }
        if count % 2 == 0 {
            return 0.;
        }
    }
    gap
}
fn seed(regions: &Regions, lo: P, hi: P, manual: &Value) -> Result<P> {
    if !manual.is_null() {
        let p = point(manual)?;
        if clearance(p, regions) > 1e-7 {
            return Ok(p);
        }
        return Err("Point outside fluid or on a boundary.".into());
    }
    let size = sub(hi, lo);
    let mut best = ([0.; 3], 0.);
    for k in 0..65 {
        let p = std::array::from_fn(|i| {
            lo[i]
                + size[i]
                    * if k == 0 {
                        0.5
                    } else {
                        (((k - 1) >> (2 * i)) % 4) as f64 * 0.25 + 0.125
                    }
        });
        let dist = clearance(p, regions);
        if dist > best.1 {
            best = (p, dist)
        }
        if dist > 0.42 * size.into_iter().fold(f64::INFINITY, f64::min) {
            break;
        }
    }
    if best.1 == 0. {
        return Err("No clear interior point. Set XYZ inside the passage.".into());
    }
    Ok(best.0)
}
fn stl(key: &str, tris: &[Tri], scale: f64) -> String {
    let mut s = format!("solid {key}\n");
    for &[a, b, c] in tris {
        let normal = cross(sub(b, a), sub(c, a));
        let len = dot(normal, normal).sqrt();
        let _ = writeln!(
            s,
            "facet normal {}\n outer loop",
            xyz(normal.map(|x| x / len))
        );
        for p in [a, b, c] {
            let _ = writeln!(s, "  vertex {}", xyz(p.map(|x| x * scale)));
        }
        s.push_str(" endloop\nendfacet\n");
    }
    format!("{s}endsolid {key}\n")
}
fn dict(dir: &Path, name: &str, body: String) -> Result<()> {
    fs::write(
        dir.join("system").join(name),
        format!(
            "FoamFile\n{{ version 2.0; format ascii; class dictionary; object {name}; }}\n{body}\n"
        ),
    )?;
    Ok(())
}
pub fn run(root: &Path, args: &Value) -> Result<Value> {
    let path = Path::new(args["path"].as_str().ok_or("missing path")?);
    if fs::metadata(path)?.len() > 48000000 {
        return Err("Maximum 48 MB input".into());
    }
    let s = fs::read_to_string(path)?;
    let mut regions = if s.trim_start().starts_with('{') {
        cad(&serde_json::from_str(&s)?)?
    } else {
        ascii(&s)?
    };
    if let Some(rename) = args["names"].as_object() {
        let mut mapped = Regions::new();
        for (key, tris) in regions {
            let label = name(rename.get(&key).and_then(Value::as_str).unwrap_or(&key))?;
            if mapped.insert(label, tris).is_some() {
                return Err("Duplicate patch name".into());
            }
        }
        regions = mapped;
    }
    let (lo, hi) = validate(&regions)?;
    let p = seed(&regions, lo, hi, &args["point"])?;
    let count = args["resolution"].as_u64().unwrap_or(12);
    if !(6..=32).contains(&count) {
        return Err("Choose 6–32 cells across the shortest span.".into());
    }
    let size = sub(hi, lo);
    let h = size.into_iter().fold(f64::INFINITY, f64::min) / count as f64;
    let cells = size.map(|d| (d / h).ceil() as usize + 5);
    if cells.iter().any(|&n| n > 800) || cells.iter().product::<usize>() > 300000 {
        return Err("Background grid too large. Reduce resolution.".into());
    }
    let dir = root.join(format!(
        "fluid-{}",
        SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos()
    ));
    fs::create_dir(&dir)?;
    let mut source = String::new();
    let mut preview = vec![];
    for (label, tris) in &regions {
        source.push_str(&stl(label, tris, 1.));
        for tri in tris.iter().step_by(1 + tris.len() / 1000) {
            preview.push(json!([label, tri]));
        }
    }
    fs::write(dir.join("fluid-mm.stl"), source)?;
    let mut report = json!({"case_dir":dir,"point":p,"min":lo,"max":hi,"patches":regions.keys().collect::<Vec<_>>(),"mesh_ok":false});
    if args["preview"] == true {
        fs::write(dir.join("preview.json"), serde_json::to_string(&preview)?)?;
        return Ok(report);
    }
    if clearance(p, &regions) < 0.25 * h {
        return Err("Point too close to surface for this grid".into());
    }
    case::generate(
        &dir,
        &sizing::grid(16, &Value::Null, "a", "b")?,
        0.1,
        0.0001,
    )?;
    for f in ["0/U", "0/p", "constant/transportProperties"] {
        fs::remove_file(dir.join(f))?;
    }
    let surfaces = dir.join("constant/triSurface");
    fs::create_dir(&surfaces)?;
    let mut geometry = String::new();
    let mut refinement = String::new();
    for (label, tris) in &regions {
        fs::write(
            surfaces.join(format!("{label}.stl")),
            stl(label, tris, 0.001),
        )?;
        let level = args["levels"]
            .get(label)
            .map_or(Some(1), Value::as_u64)
            .ok_or("invalid patch level")?;
        if !(1..=3).contains(&level) {
            return Err("Patch levels must be 1-3".into());
        }
        let typ = if label.contains("wall") {
            "wall"
        } else {
            "patch"
        };
        writeln!(
            geometry,
            "{label}.stl {{ type triSurfaceMesh; name {label}; }}"
        )?;
        writeln!(
            refinement,
            "{label} {{ level ({level} {level}); patchInfo {{ type {typ}; }} }}"
        )?;
    }
    // Offset the background lattice so the selected point lies at a cell centre.
    let a: P = std::array::from_fn(|i| p[i] - (((p[i] - lo[i]) / h).floor() + 2.5) * h);
    let b: P = std::array::from_fn(|i| a[i] + cells[i] as f64 * h);
    let corners = [0, 1, 3, 2, 4, 5, 7, 6]
        .map(|k| {
            format!(
                "({})",
                xyz(std::array::from_fn(|i| if k & (1 << i) == 0 {
                    a[i]
                } else {
                    b[i]
                }))
            )
        })
        .join(" ");
    let [nx, ny, nz] = cells;
    dict(&dir,"blockMeshDict",format!("scale 0.001;
vertices ({corners});
blocks (hex (0 1 2 3 4 5 6 7) ({nx} {ny} {nz}) simpleGrading (1 1 1));
boundary (outside {{ type patch; faces ((0 4 7 3)(1 2 6 5)(0 1 5 4)(3 7 6 2)(0 3 2 1)(4 5 6 7)); }});"))?;
    dict(
        &dir,
        "meshQualityDict",
        "#includeEtc \"caseDicts/mesh/generation/meshQualityDict.cfg\"".into(),
    )?;
    dict(
        &dir,
        "snappyHexMeshDict",
        format!(
            r#"#includeEtc "caseDicts/mesh/generation/snappyHexMeshDict.cfg"
addLayers false;
geometry {{ {geometry} }}
castellatedMeshControls
{{
 maxGlobalCells 600000;
 refinementSurfaces {{ {refinement} }}
 refinementRegions {{}}
 locationInMesh ({});
}}
addLayersControls {{ layers {{}} }}
"#,
            xyz(p.map(|v| v / 1000.))
        ),
    )?;
    foam(&dir, "fluid")?;
    let log = fs::read_to_string(dir.join("check.log"))?;
    let boundary = fs::read_to_string(dir.join("constant/polyMesh/boundary"))?;
    let mut patch_counts = BTreeMap::new();
    for chunk in boundary.split('}') {
        let Some((header, body)) = chunk.rsplit_once('{') else {
            continue;
        };
        if let Some(number) = body
            .split_once("nFaces")
            .and_then(|(_, s)| s.split(';').next())
        {
            let key = header.split_whitespace().last().ok_or("missing patch")?;
            let n = number.trim().parse::<usize>()?;
            if n > 0 && !regions.contains_key(key) {
                return Err(format!("Unexpected exposed boundary {key}").into());
            }
            if n > 0 {
                patch_counts.insert(key, n);
            }
        }
    }
    if patch_counts.len() != regions.len() {
        return Err("Missing patch. Check the dot and increase resolution.".into());
    }
    let stat = |key: &str| {
        log.lines().find_map(|s| {
            s.trim()
                .strip_prefix(key)?
                .split_whitespace()
                .next()?
                .parse::<f64>()
                .ok()
        })
    };
    if !log.contains("Mesh OK.") || stat("Number of regions:") != Some(1.) {
        return Err("Expected one connected checked fluid region".into());
    }
    let volume = log
        .split_once("Total volume = ")
        .and_then(|(_, s)| s.split_whitespace().next())
        .ok_or("missing volume")?
        .trim_end_matches('.')
        .parse::<f64>()?;
    let expected = regions
        .values()
        .flatten()
        .map(|&[a, b, c]| dot(sub(a, lo), cross(sub(b, lo), sub(c, lo))) / 6.)
        .sum::<f64>()
        .abs();
    let difference = (volume * 1e9 / expected - 1.).abs();
    if !difference.is_finite() || difference > 0.05 {
        return Err("Mesh volume differs from the closed fluid STL by over 5%. Check normals, connectivity and resolution.".into());
    }
    report["stl_mm3"] = json!(expected);
    report["volume_difference"] = json!(difference);
    report["mesh_ok"] = json!(true);
    report["faces"] = json!(patch_counts);
    report["volume_mm3"] = json!(volume * 1e9);
    report["cells"] = json!(stat("cells:"));
    fs::write(
        dir.join("fluid.json"),
        serde_json::to_string_pretty(&report)?,
    )?;
    Ok(report)
}

#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn exclude_obstacle_and_exterior() -> Result<()> {
        let parts = ascii(include_str!("../examples/dual-inlet.stl"))?;
        let (lo, hi) = validate(&parts)?;
        assert!(seed(&parts, lo, hi, &json!([30, 0, 0])).is_err());
        assert!(seed(&parts, lo, hi, &json!([85, 0, 0])).is_err());
        assert!(seed(&parts, lo, hi, &json!([10, 0, 0])).is_ok());
        assert!(clearance(seed(&parts, lo, hi, &Value::Null)?, &parts) > 0.);
        let mut open = parts;
        open.get_mut("inlet_1").ok_or("missing inlet")?.pop();
        assert!(validate(&open).is_err());
        Ok(())
    }
}
