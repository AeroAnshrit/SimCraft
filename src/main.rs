mod case;
mod fluid;
mod mesh;
mod pipe;
mod sizing;
use serde_json::{Value, json};
use solidcraft_mcp_server::{Info, Server, Tools, text_result};
use std::{
    env,
    f64::consts::PI,
    fs,
    io::{self, Write},
    path::{Path, PathBuf},
    process::{Command, Stdio},
    time::{SystemTime, UNIX_EPOCH},
};
type Result<T> = std::result::Result<T, Box<dyn std::error::Error>>;

fn foam(root: &Path, mode: &str) -> Result<String> {
    #[cfg(windows)]
    let mut cmd = {
        let mut c = Command::new("wsl.exe");
        c.args(["-d", "Ubuntu", "--exec"]);
        c
    };
    #[cfg(not(windows))]
    let mut cmd = Command::new("env");
    if env::var_os("SIMCRAFT_LOG").is_some() {
        eprintln!("SIMCRAFT_CASE {}", root.display());
    }
    let mut child = cmd
        .current_dir(root)
        .args([
            "timeout",
            "-k",
            "2",
            if mode == "fluid" || mode == "run" {
                "180"
            } else {
                "75"
            },
            "bash",
            "-s",
            "--",
            mode,
        ])
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped())
        .spawn()?;
    child
        .stdin
        .take()
        .ok_or("no stdin")?
        .write_all(include_str!("run.sh").replace('\r', "").as_bytes())?;
    let out = child.wait_with_output()?;
    if !out.status.success() {
        let mut msg = format!(
            "OpenFOAM {} in {}: {}",
            out.status,
            root.display(),
            String::from_utf8_lossy(&out.stderr)
        );
        for file in ["solve.log", "check.log", "snappy.log", "mesh.log"] {
            if let Ok(log) = fs::read_to_string(root.join(file)) {
                msg.push_str(
                    &log.lines()
                        .rev()
                        .take(18)
                        .collect::<Vec<_>>()
                        .into_iter()
                        .rev()
                        .collect::<Vec<_>>()
                        .join("\n"),
                );
                break;
            }
        }
        return Err(msg.into());
    }
    Ok(String::from_utf8(out.stdout)?)
}

// Startup Couette flow, y normalized by the gap and time by H^2/nu.
fn exact(y: f64) -> f64 {
    y + (1..=12)
        .map(|k| {
            let a = k as f64 * PI;
            2. * (-1f64).powi(k) * (a * y).sin() * (-0.2 * a * a).exp() / a
        })
        .sum::<f64>()
}
fn evaluate(dir: &Path, grid: &sizing::Grid, speed: f64, nu: f64, args: &Value) -> Result<Value> {
    let n = grid.count;
    let center = |j: usize| (grid.edges[j] + grid.edges[j + 1]) / 2.;
    let end = 2e-5 / nu;
    let folder = fs::read_dir(dir)?
        .flatten()
        .find(|e| {
            e.file_name()
                .to_string_lossy()
                .parse::<f64>()
                .is_ok_and(|t| (t / end - 1.).abs() < 1e-8)
        })
        .ok_or("missing final time")?;
    let field = fs::read_to_string(folder.path().join("U"))?;
    let body = field
        .split_once("internalField")
        .and_then(|(_, s)| s.split_once(';'))
        .ok_or("missing internalField")?
        .0;
    let mut sums = vec![0.; n];
    let mut count = 0;
    let mut err = 0f64;
    for line in body
        .lines()
        .map(str::trim)
        .filter(|s| s.starts_with('(') && s.ends_with(')'))
    {
        let v = line[1..line.len() - 1]
            .split_whitespace()
            .map(str::parse::<f64>)
            .collect::<std::result::Result<Vec<_>, _>>()?;
        if v.len() != 3 || v.iter().any(|x| !x.is_finite()) || count >= 4 * n {
            return Err("invalid velocity field".into());
        }
        let row = count / 4;
        sums[row] += v[0] / 4.;
        let u = exact(center(row)) * speed;
        err = err.max((v[0] - u).hypot(v[1]).hypot(v[2]) / speed);
        count += 1;
    }
    if count != 4 * n {
        return Err("wrong cell count".into());
    }
    let mut csv = String::from("y_m,mean_ux_m_s,analytic_ux_m_s\n");
    for (j, val) in sums.iter().enumerate() {
        let y = center(j);
        csv.push_str(&format!("{},{val},{}\n", y * 0.01, exact(y) * speed));
    }
    fs::write(dir.join("profile.csv"), csv)?;
    let report = json!({"case_dir":dir,"solver":"OpenFOAM v2406 icoFoam","case":"startup Couette","gap_m":0.01,"speed_m_s":speed,"nu_m2_s":nu,"re":speed*0.01/nu,"end_s":end,"cells":count,"steps":case::steps(grid.equivalent),"inputs":args,"mesh_ok":true,"max_error_fraction_of_wall_speed":err,"threshold":0.005,"passed":err<=0.005});
    fs::write(
        dir.join("report.json"),
        serde_json::to_string_pretty(&report)?,
    )?;
    Ok(report)
}
struct Engine(PathBuf);
impl Engine {
    fn execute(&self, name: &str, args: &Value) -> Result<Value> {
        match name {
            "doctor" => Ok(
                json!({"executables":foam(&self.0,"doctor")?.lines().collect::<Vec<_>>(),"root":self.0}),
            ),
            "pipe" => pipe::solve(&self.0, args),
            "couette" => {
                if args
                    .as_object()
                    .ok_or("expected JSON object")?
                    .keys()
                    .any(|k| !matches!(k.as_str(), "rows" | "speed" | "nu" | "bottom" | "top"))
                {
                    return Err("unknown parameter".into());
                }
                let n = args
                    .get("rows")
                    .map_or(Some(32), Value::as_u64)
                    .ok_or("expected integer rows")?;
                let speed = args
                    .get("speed")
                    .map_or(Some(0.1), Value::as_f64)
                    .ok_or("expected numeric speed")?;
                let nu = args
                    .get("nu")
                    .map_or(Some(0.0001), Value::as_f64)
                    .ok_or("expected numeric nu")?;
                if !(8..=64).contains(&n)
                    || !(0.001..=1.).contains(&speed)
                    || !(1e-6..=0.001).contains(&nu)
                    || speed * 0.01 / nu > 100.000001
                {
                    return Err(
                        "require rows 8..64, speed 0.001..1 m/s, nu 1e-6..0.001 m²/s and Re <= 100"
                            .into(),
                    );
                }
                let dir = self.0.join(format!(
                    "couette-{}",
                    SystemTime::now().duration_since(UNIX_EPOCH)?.as_nanos()
                ));
                fs::create_dir(&dir)?;
                let grid = sizing::grid(n as usize, args, "bottom", "top")?;
                case::generate(&dir, &grid, speed, nu)?;
                foam(&dir, "run")?;
                evaluate(&dir, &grid, speed, nu, args)
            }
            _ => Err(
                "usage: simcraft doctor | couette/mesh/fluid/pipe [JSON] | mcp [runs_directory]"
                    .into(),
            ),
        }
    }
}
impl Tools for Engine {
    fn instructions(&self) -> String {
        "Run startup Couette or steady pipe flow. Check passed and report numerical error. No arbitrary geometry support.".into()
    }
    fn list(&mut self) -> Vec<Value> {
        vec![
            json!({"name":"doctor","description":"Check OpenFOAM v2406 tools","inputSchema":{"type":"object","properties":{},"additionalProperties":false}}),
            json!({"name":"pipe","description":"Run a checked laminar axisymmetric OpenFOAM pipe case. Dimensions in mm, inlet in m/s, kinematic viscosity in m2/s. Returns profile and flow checks.","inputSchema":{"type":"object","additionalProperties":false,"properties":{"inletFactor":{"type":"integer","minimum":1,"maximum":3},"outletFactor":{"type":"integer","minimum":1,"maximum":3},"wallFactor":{"type":"integer","minimum":1,"maximum":3},"length":{"type":"number","default":100},"radius":{"type":"number","default":10},"axial":{"type":"integer","minimum":4,"maximum":500,"default":100},"radial":{"type":"integer","minimum":3,"maximum":128,"default":20},"inlet":{"type":"number","default":0.0005},"viscosity":{"type":"number","default":0.000001}}}}),
            json!({"name":"couette","description":"Run a 10 mm startup Couette benchmark and save a new case, profile and verification report. Re = speed * 0.01 / nu must be <= 100.","inputSchema":{"type":"object","additionalProperties":false,"properties":{
            "bottom":{"type":"integer","minimum":1,"maximum":3},"top":{"type":"integer","minimum":1,"maximum":3},"rows":{"type":"integer","minimum":8,"maximum":64,"default":32},
            "speed":{"type":"number","description":"Wall speed in m/s","minimum":0.001,"maximum":1,"default":0.1},
            "nu":{"type":"number","description":"Kinematic viscosity in m²/s","minimum":0.000001,"maximum":0.001,"default":0.0001}
            }}}),
        ]
    }
    fn call(&mut self, name: &str, args: &Value) -> Value {
        match self.execute(name, args) {
            Ok(v) => text_result(v.to_string(), v["passed"] == false),
            Err(e) => text_result(e.to_string(), true),
        }
    }
}
fn main() -> Result<()> {
    let mut args = env::args().skip(1);
    let cmd = args.next().unwrap_or_default();
    let root = if cmd == "mcp" {
        args.next().unwrap_or("runs".into())
    } else {
        "runs".into()
    };
    fs::create_dir_all(&root)?;
    let engine = Engine(env::current_dir()?.join(root));
    if cmd == "mcp" {
        Server::new(
            Info {
                name: "simcraft",
                title: "SimCraft",
                version: env!("CARGO_PKG_VERSION"),
                max_line: 1048576,
            },
            engine,
        )
        .serve(io::stdin().lock(), io::stdout().lock())?;
    } else {
        let params = serde_json::from_str(&args.next().unwrap_or("{}".into()))?;
        let v = if cmd == "fluid" {
            fluid::run(&engine.0, &params)?
        } else if cmd == "mesh" {
            mesh::generate(&engine.0, &params)?
        } else {
            engine.execute(&cmd, &params)?
        };
        println!("{}", serde_json::to_string_pretty(&v)?);
        if v["passed"] == false {
            return Err("verification failed".into());
        }
    }
    Ok(())
}
