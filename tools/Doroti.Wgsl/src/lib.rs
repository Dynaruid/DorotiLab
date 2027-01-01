//! Build-time compiler for Doroti effects. One WGSL source and one definition give
//! the standalone GPU variants, the Skia runtime effect, or both.
use std::{
    fs,
    path::{Path, PathBuf},
};

pub mod build;
pub mod definition;
pub mod diag;
mod gpu;
mod skia_cs;
mod sksl;

use definition::Definition;
use diag::{Result, SourceMap, file_error};
use sha2::{Digest, Sha256};

pub const COMPILER: &str = concat!("doroti-wgsl/", env!("CARGO_PKG_VERSION"), "+naga/30.0.2");
/// Bumped whenever the generated files change for unchanged inputs.
pub const GENERATION: u32 = 1;
pub const SKSL_FILE: &str = "effect.sksl";
pub const SKIA_CS_FILE: &str = "Skia.g.cs";
pub const GPU_CS_FILE: &str = "Parameters.g.cs";
pub const MANIFEST_FILE: &str = "manifest.json";

pub fn hash(bytes: &[u8]) -> String {
    format!("{:x}", Sha256::digest(bytes))
}

/// Generated files of one effect, in the order they were produced.
#[derive(Default)]
pub struct Files(pub Vec<(String, Vec<u8>)>);

impl Files {
    pub fn put(&mut self, name: &str, bytes: Vec<u8>) {
        self.0.retain(|(existing, _)| existing != name);
        self.0.push((name.into(), bytes));
    }

    pub fn get(&self, name: &str) -> Result<&[u8]> {
        self.0
            .iter()
            .find(|(existing, _)| existing == name)
            .map(|(_, bytes)| bytes.as_slice())
            .ok_or_else(|| format!("Missing generated file {name}").into())
    }
}

#[derive(Clone, Copy, PartialEq, Eq)]
pub enum Command {
    Validate,
    Reflect,
    Compile,
}

/// Names the build gives a Skia effect in the consuming assembly.
#[derive(Clone)]
pub struct Options {
    pub namespace: String,
    /// Logical name of the embedded SkSL resource.
    pub resource_name: String,
    /// Application asset key; unused by framework effects.
    pub asset_key: String,
}

/// Everything read for one effect, before any of it is compiled.
pub struct Inputs {
    pub definition: Definition,
    pub definition_path: String,
    pub definition_bytes: Vec<u8>,
    pub map: SourceMap,
    /// Common files in order, then the source: canonical path and content hash.
    pub files: Vec<(PathBuf, String)>,
}

fn display(path: &Path) -> String {
    path.to_string_lossy().into_owned()
}

/// Reads the definition and its sources. An explicit source must be the file a
/// schema 2 definition names.
pub fn load(definition_path: &Path, explicit_source: Option<&Path>) -> Result<Inputs> {
    let definition_name = display(definition_path);
    let definition_bytes = fs::read(definition_path)
        .map_err(|e| file_error("DOROTIWGSL003", &definition_name, format!("Cannot read the definition: {e}")))?;
    let definition = Definition::parse(&definition_bytes, &definition_name)?;
    let mut map = SourceMap::new();
    let mut files = Vec::new();
    let mut read = |path: &Path, normalize: bool| -> Result<()> {
        let name = display(path);
        let text = fs::read_to_string(path)
            .map_err(|e| file_error("DOROTIWGSL003", &name, format!("Cannot read the WGSL source: {e}")))?;
        // Line endings of a checkout must not change hashes or generated text.
        let text = if normalize {
            text.replace("\r\n", "\n")
        } else {
            text
        };
        files.push((
            fs::canonicalize(path).unwrap_or_else(|_| path.to_path_buf()),
            hash(text.as_bytes()),
        ));
        map.push(&name, &text);
        Ok(())
    };
    match &definition.source {
        None => {
            let source = explicit_source.ok_or_else(|| {
                file_error(
                    "DOROTIWGSL003",
                    &definition_name,
                    "A schema 1 definition is compiled together with its WGSL source path",
                )
            })?;
            let text = fs::read_to_string(source)?;
            files.push((
                fs::canonicalize(source).unwrap_or_else(|_| source.to_path_buf()),
                hash(text.as_bytes()),
            ));
            // Schema 1 passes the authored bytes through unchanged.
            map = SourceMap::single(&display(source), text);
        }
        Some(relative) => {
            let directory = definition_path.parent().unwrap_or(Path::new(""));
            let source = directory.join(relative);
            if let Some(explicit) = explicit_source {
                let same = match (fs::canonicalize(explicit), fs::canonicalize(&source)) {
                    (Ok(a), Ok(b)) => a == b,
                    _ => false,
                };
                if !same {
                    return Err(file_error(
                        "DOROTIWGSL003",
                        &definition_name,
                        format!(
                            "The definition's source '{relative}' is not the WGSL file it was given with, {}",
                            display(explicit)
                        ),
                    )
                    .into());
                }
            }
            for common in &definition.common {
                read(&directory.join(common), true)?;
            }
            read(&source, true)?;
        }
    }
    Ok(Inputs {
        definition,
        definition_path: definition_name,
        definition_bytes,
        map,
        files,
    })
}

/// What a compiled Skia effect contributes to its assembly.
pub struct SkiaSummary {
    pub sha256: String,
    pub length: usize,
}

pub struct Compiled {
    pub files: Files,
    pub skia: Option<SkiaSummary>,
}

pub fn compile(command: Command, inputs: &Inputs, options: &Options) -> Result<Compiled> {
    let definition = &inputs.definition;
    let map = &inputs.map;
    let module = naga::front::wgsl::parse_str(&map.text).map_err(|e| map.parse_error(&e))?;
    let info = naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::empty(),
    )
    .validate(&module)
    .map_err(|e| map.validation_error(&e, None))?;
    let mut layout = naga::proc::Layouter::default();
    layout.update(module.to_ctx())?;

    let gpu = if definition.gpu_backends.is_empty() {
        None
    } else {
        Some(gpu::reflect(&module, &layout, definition, map)?)
    };
    let skia = match &definition.skia {
        None => None,
        Some(config) => {
            let fragment = gpu.as_ref().map(|r| &module.entry_points[r.entry].function);
            Some(
                sksl::generate(&module, &info, config, fragment).map_err(|sksl::Error(span, why)| {
                    map.at(span, "DOROTIWGSL004", Some(definition::SKIA_BACKEND), why)
                })?,
            )
        }
    };
    if !definition::is_identifier(&definition.asset_id) {
        // Schema 1 reported this after validation; a C# name is only needed to generate.
        if command != Command::Validate || definition.schema != 1 {
            return Err(file_error(
                "DOROTIWGSL003",
                &inputs.definition_path,
                "assetId must be a C# identifier using ASCII letters, digits and underscore",
            )
            .into());
        }
    }
    let mut files = Files::default();
    if command == Command::Validate {
        return Ok(Compiled { files, skia: None });
    }

    let source_hash = hash(map.text.as_bytes());
    let definition_hash = hash(&inputs.definition_bytes);
    let mut manifest = serde_json::Map::new();
    let mut put = |key: &str, value: serde_json::Value| {
        manifest.insert(key.into(), value);
    };
    put("schema", definition.schema.into());
    put("abi", 1.into());
    put("compiler", COMPILER.into());
    put("assetId", definition.asset_id.clone().into());
    put("sourceHash", source_hash.clone().into());
    put("definitionHash", definition_hash.clone().into());
    let mut variants = Vec::new();
    if let Some(reflection) = &gpu {
        variants = gpu::emit(
            &module,
            &info,
            &layout,
            &map.text,
            reflection,
            definition,
            map,
            &mut files,
        )?;
        put(
            "entryPoint",
            module.entry_points[reflection.entry].name.clone().into(),
        );
        put("stage", "fragment".into());
        put("bindings", reflection.resources.clone().into());
        put("inputFilter", definition.input_filter.clone().into());
        put("inputMipLevels", definition.input_mip_levels.into());
        put("uniformSize", reflection.uniform_size.into());
        put("fields", serde_json::to_value(&reflection.uniform_fields)?);
        put("variants", variants.clone().into());
    }
    let mut summary = None;
    if definition.schema != 1 {
        put(
            "requiredBackends",
            definition
                .gpu_backends
                .iter()
                .cloned()
                .chain(skia.as_ref().map(|_| definition::SKIA_BACKEND.to_string()))
                .collect::<Vec<_>>()
                .into(),
        );
        if let Some(id) = &definition.framework_id {
            put("frameworkId", id.clone().into());
        }
    }
    if let (Some(output), Some(config)) = (&skia, &definition.skia) {
        let bytes = output.source.as_bytes().to_vec();
        let digest = hash(&bytes);
        put(
            "skia",
            serde_json::json!({
                "entryPoint": config.entry_point,
                "usage": config.usage.name(),
                "coordinates": "local",
                "file": SKSL_FILE,
                "sha256": digest,
                "length": bytes.len(),
                "resourceName": options.resource_name,
                "floatCount": output.float_count,
                "wgslSize": output.wgsl_size,
                "uniforms": output.uniforms.iter().map(|u| serde_json::json!({
                    "name": u.name, "sourceName": u.source_name, "type": u.ty,
                    "wgslOffset": u.wgsl_offset, "floatOffset": u.float_offset, "floatCount": u.float_count,
                })).collect::<Vec<_>>(),
                "children": config.children.iter().enumerate().map(|(index, c)| serde_json::json!({
                    "name": c.name, "sample": c.sample, "index": index,
                })).collect::<Vec<_>>(),
            }),
        );
        summary = Some(SkiaSummary {
            sha256: digest.clone(),
            length: bytes.len(),
        });
        files.put(SKSL_FILE, bytes);
        if command == Command::Compile {
            let code = skia_cs::generate(
                definition,
                config,
                output,
                options,
                &source_hash,
                &definition_hash,
                &digest,
            )
            .map_err(|why| file_error("DOROTIWGSL003", &inputs.definition_path, why))?;
            files.put(SKIA_CS_FILE, code.into_bytes());
        }
    }
    files.put(
        MANIFEST_FILE,
        serde_json::to_vec_pretty(&serde_json::Value::Object(manifest))?,
    );
    if command == Command::Compile
        && let Some(reflection) = &gpu
    {
        let code = gpu::csharp(definition, reflection, &variants, &files)?;
        files.put(GPU_CS_FILE, code.into_bytes());
    }
    Ok(Compiled {
        files,
        skia: summary,
    })
}

/// The names one effect gets when it is compiled by itself.
pub fn default_options(inputs: &Inputs) -> Options {
    let stem = inputs
        .files
        .last()
        .and_then(|(path, _)| path.file_stem())
        .map(|s| s.to_string_lossy().into_owned())
        .unwrap_or_else(|| inputs.definition.asset_id.clone());
    Options {
        namespace: "Doroti.Generated".into(),
        resource_name: format!("Doroti.Shaders.{stem}.sksl"),
        asset_key: format!("shaders/{stem}.sksl"),
    }
}

const USAGE: &str = "Usage: doroti-wgsl <compile|validate|reflect|generate> [source.wgsl] definition.effect.json output-directory\n       doroti-wgsl build @request-file\n       doroti-wgsl check @request-file\n       doroti-wgsl inputs definition.effect.json...\n       doroti-wgsl --version";

pub fn run(args: Vec<String>) -> Result<()> {
    match args.first().map(String::as_str) {
        Some("--version") if args.len() == 1 => {
            println!("{COMPILER}");
            return Ok(());
        }
        Some("build") if args.len() == 2 => return build::run(&args[1]),
        Some("check") if args.len() == 2 => return build::check(&args[1]),
        Some("inputs") if args.len() >= 2 => return build::inputs(&args[1..]),
        _ => {}
    }
    let command = match args.first().map(String::as_str) {
        Some("validate") => Command::Validate,
        Some("reflect") => Command::Reflect,
        Some("compile" | "generate") => Command::Compile,
        _ => return Err(USAGE.into()),
    };
    let (source, definition, output) = match args.len() {
        4 => (Some(Path::new(&args[1])), Path::new(&args[2]), &args[3]),
        3 => (None, Path::new(&args[1]), &args[2]),
        _ => return Err(USAGE.into()),
    };
    let inputs = load(definition, source)?;
    let compiled = compile(command, &inputs, &default_options(&inputs))?;
    if command == Command::Validate {
        return Ok(());
    }
    let output = Path::new(output);
    fs::create_dir_all(output)?;
    for (name, bytes) in &compiled.files.0 {
        fs::write(output.join(name), bytes)?;
    }
    Ok(())
}
