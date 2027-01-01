//! Effect definitions. Schema 1 describes one standalone GPU effect; schema 2 also
//! names its sources and may ask for a Skia runtime effect.
use crate::diag::{Result, file_error};
use serde::Deserialize;

pub const MAX_INPUT_MIP_LEVELS: u32 = 12;
pub const SKIA_BACKEND: &str = "skia-runtime";
pub const GPU_BACKENDS: [&str; 4] = [
    "vulkan-fragment",
    "webgpu-fragment",
    "webgl2-fragment",
    "metal-fragment",
];
pub const MAX_CHILDREN: usize = 8;

#[derive(Deserialize)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
struct Raw {
    schema: u32,
    asset_id: String,
    #[serde(default)]
    entry_point: Option<String>,
    required_backends: Vec<String>,
    // Optional input sampling. Absent keys keep the original point-sampled, single-level input.
    #[serde(default)]
    input_filter: Option<String>,
    #[serde(default)]
    input_mip_levels: Option<u32>,
    #[serde(default)]
    framework_id: Option<String>,
    #[serde(default)]
    source: Option<String>,
    #[serde(default)]
    common: Option<Vec<String>>,
    #[serde(default)]
    skia: Option<Skia>,
}

#[derive(Deserialize, Clone, Copy, PartialEq, Eq, Debug)]
#[serde(rename_all = "kebab-case")]
pub enum Usage {
    Paint,
    ImageFilter,
}

impl Usage {
    pub fn name(self) -> &'static str {
        match self {
            Usage::Paint => "paint",
            Usage::ImageFilter => "image-filter",
        }
    }
}

#[derive(Deserialize, Clone, Copy, PartialEq, Eq, Debug, Default)]
#[serde(rename_all = "lowercase")]
pub enum Coordinates {
    #[default]
    Local,
}

#[derive(Deserialize, Clone)]
#[serde(rename_all = "camelCase", deny_unknown_fields)]
pub struct Skia {
    pub entry_point: String,
    pub usage: Usage,
    #[serde(default)]
    pub coordinates: Coordinates,
    #[serde(default)]
    pub children: Vec<Child>,
}

#[derive(Deserialize, Clone)]
#[serde(deny_unknown_fields)]
pub struct Child {
    pub name: String,
    pub sample: String,
}

pub struct Definition {
    pub schema: u32,
    pub asset_id: String,
    pub framework_id: Option<String>,
    /// GPU fragment entry point; present exactly when a GPU backend is required.
    pub entry_point: Option<String>,
    pub gpu_backends: Vec<String>,
    pub input_filter: String,
    pub input_mip_levels: u32,
    /// Relative to the definition, schema 2 only.
    pub source: Option<String>,
    pub common: Vec<String>,
    pub skia: Option<Skia>,
}

pub fn is_identifier(name: &str) -> bool {
    !name.is_empty()
        && name
            .chars()
            .enumerate()
            .all(|(i, c)| c.is_ascii_alphabetic() || c == '_' || (i > 0 && c.is_ascii_digit()))
}

fn relative(path: &str) -> bool {
    !path.is_empty()
        && !path.contains('\\')
        && !path.contains(':')
        && !path.starts_with('/')
        && path.split('/').all(|part| !part.is_empty() && part != "." && part != "..")
}

impl Definition {
    pub fn parse(bytes: &[u8], path: &str) -> Result<Self> {
        let fail = |message: String| -> Box<dyn std::error::Error> {
            Box::new(file_error("DOROTIWGSL003", path, message))
        };
        let raw: Raw = serde_json::from_slice(bytes).map_err(|e| {
            let mut diagnostic = file_error("DOROTIWGSL003", path, e.to_string());
            diagnostic.line = e.line().max(1) as u32;
            diagnostic.column = e.column().max(1) as u32;
            diagnostic
        })?;
        if !(1..=2).contains(&raw.schema)
            || raw.asset_id.is_empty()
            || raw.required_backends.is_empty()
        {
            return Err(fail(
                "Definition requires schema 1 or 2, assetId and requiredBackends".into(),
            ));
        }
        let mut gpu_backends = Vec::new();
        let mut skia_requested = false;
        for (i, backend) in raw.required_backends.iter().enumerate() {
            if raw.required_backends[..i].contains(backend) {
                return Err(fail(format!("requiredBackends repeats {backend}")));
            }
            if GPU_BACKENDS.contains(&backend.as_str()) {
                gpu_backends.push(backend.clone());
            } else if backend == SKIA_BACKEND && raw.schema == 2 {
                skia_requested = true;
            } else {
                return Err(fail(format!(
                    "Unknown requiredBackends profile {backend}{}",
                    if backend == SKIA_BACKEND {
                        "; it needs schema 2"
                    } else {
                        ""
                    }
                )));
            }
        }
        let input_filter = raw.input_filter.as_deref().unwrap_or("nearest");
        if !["nearest", "linear"].contains(&input_filter) {
            return Err(fail("inputFilter must be \"nearest\" or \"linear\"".into()));
        }
        let input_mip_levels = raw.input_mip_levels.unwrap_or(1);
        if !(1..=MAX_INPUT_MIP_LEVELS).contains(&input_mip_levels) {
            return Err(fail(format!(
                "inputMipLevels must be between 1 and {MAX_INPUT_MIP_LEVELS}"
            )));
        }
        if raw.schema == 1 {
            if raw.source.is_some()
                || raw.common.is_some()
                || raw.skia.is_some()
                || raw.framework_id.is_some()
            {
                return Err(fail(
                    "source, common, skia and frameworkId need schema 2".into(),
                ));
            }
            if raw.entry_point.is_none() {
                return Err(fail("Definition requires entryPoint".into()));
            }
        } else {
            match &raw.source {
                Some(source) if relative(source) => {}
                _ => {
                    return Err(fail(
                        "schema 2 requires source, a path below the definition's directory written with '/'".into(),
                    ));
                }
            }
            let common = raw.common.as_deref().unwrap_or_default();
            for (i, file) in common.iter().enumerate() {
                if !relative(file) || common[..i].contains(file) || Some(file) == raw.source.as_ref()
                {
                    return Err(fail(format!(
                        "common file '{file}' must be a distinct path below the definition's directory written with '/'"
                    )));
                }
            }
            if gpu_backends.is_empty() != raw.entry_point.is_none() {
                return Err(fail(
                    "entryPoint names the GPU fragment entry point: give it exactly when a GPU backend is required".into(),
                ));
            }
            if skia_requested != raw.skia.is_some() {
                return Err(fail(format!(
                    "The skia section is given exactly when requiredBackends lists {SKIA_BACKEND}"
                )));
            }
            if (raw.input_filter.is_some() || raw.input_mip_levels.is_some())
                && gpu_backends.is_empty()
            {
                return Err(fail(
                    "inputFilter and inputMipLevels describe the GPU input; Skia children are sampled as the caller binds them".into(),
                ));
            }
        }
        if let Some(skia) = &raw.skia {
            if !is_identifier(&skia.entry_point) {
                return Err(fail("skia.entryPoint must name a WGSL function".into()));
            }
            if skia.children.len() > MAX_CHILDREN {
                return Err(fail(format!(
                    "A Skia effect takes at most {MAX_CHILDREN} children"
                )));
            }
            for (i, child) in skia.children.iter().enumerate() {
                if !is_identifier(&child.name) || !is_identifier(&child.sample) {
                    return Err(fail(format!(
                        "skia.children[{i}] needs name and sample identifiers"
                    )));
                }
                if skia.children[..i]
                    .iter()
                    .any(|c| c.name == child.name || c.sample == child.sample)
                {
                    return Err(fail(format!(
                        "skia.children[{i}] repeats a child name or sample function"
                    )));
                }
            }
            if skia.usage == Usage::ImageFilter && skia.children.is_empty() {
                return Err(fail(
                    "An image-filter needs children[0], the filtered input".into(),
                ));
            }
            if !gpu_backends.is_empty() && skia.children.len() > 1 {
                return Err(fail(format!(
                    "[{}] A GPU effect has one input; a second child needs a Skia-only definition",
                    gpu_backends[0]
                )));
            }
        }
        if let Some(id) = &raw.framework_id
            && (id.is_empty()
                || !id
                    .chars()
                    .all(|c| c.is_ascii_lowercase() || c.is_ascii_digit() || c == '.' || c == '-'))
        {
            return Err(fail(
                "frameworkId uses lowercase ASCII letters, digits, '.' and '-'".into(),
            ));
        }
        Ok(Self {
            schema: raw.schema,
            asset_id: raw.asset_id,
            framework_id: raw.framework_id,
            entry_point: raw.entry_point,
            gpu_backends,
            input_filter: input_filter.into(),
            input_mip_levels,
            source: raw.source,
            common: raw.common.unwrap_or_default(),
            skia: raw.skia,
        })
    }
}
