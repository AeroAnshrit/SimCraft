use super::*;

/// Uniform bands adjacent to the two boundaries. Extra cells subdivide only
/// the outer quarters. Explicit counts are shared with sampling and the UI.
pub struct Grid {
    pub count: usize,
    pub spec: String,
    pub edges: Vec<f64>,
    pub equivalent: usize,
}
pub fn grid(n: usize, settings: &Value, low: &str, high: &str) -> Result<Grid> {
    let factor = |key: &str| -> Result<usize> {
        let v = settings
            .get(key)
            .map_or(Some(1), Value::as_u64)
            .ok_or("invalid refinement")?;
        if !(1..=3).contains(&v) {
            return Err("Use refinement factors 1, 2 or 3".into());
        }
        Ok(v as usize)
    };
    let (a, b) = (factor(low)?, factor(high)?);
    let q = (n / 4).max(1);
    let c = n - 2 * q;
    let count = q * (a + b) + c;
    let mut edges = vec![0.];
    let mut spec = String::from("(");
    for (width, k) in [(q, q * a), (c, c), (q, q * b)] {
        let start = *edges.last().ok_or("missing start")?;
        for j in 1..=k {
            edges.push(start + (j * width) as f64 / (n * k) as f64);
        }
        spec += &format!("({width} {k} 1)");
    }
    spec.push(')');
    Ok(Grid {
        count,
        spec,
        edges,
        equivalent: n * a.max(b),
    })
}
#[cfg(test)]
mod tests {
    use super::*;
    #[test]
    fn refine_only_at_requested_end() -> Result<()> {
        let g = grid(20, &json!({"wall":2}), "axis", "wall")?;
        assert_eq!(g.count, 25);
        assert!((g.edges[15] - 0.75).abs() < 1e-9);
        assert!((g.edges[24] - 0.975).abs() < 1e-9);
        Ok(())
    }
}
