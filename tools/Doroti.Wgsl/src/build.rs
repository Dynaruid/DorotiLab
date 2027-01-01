//! One project's effects, built together: the same inputs write nothing, a changed
//! input regenerates the effects that read it, and an effect that fails or is
//! removed leaves no earlier output behind for the build to pick up.
use crate::diag::{Result, file_error};
use crate::{Command, GENERATION, GPU_CS_FILE, Inputs, Options, SKIA_CS_FILE, SKSL_FILE, hash};
use std::{
    collections::{BTreeMap, BTreeSet},
    fs,
    path::{Path, PathBuf},
};

pub const ITEMS_FILE: &str = "effects.items";
pub const ASSETS_FILE: &str = "shader-assets.json";
pub const ASSETS_SCHEMA: &str = "doroti.generated-shader-assets/v1";
const STATE_FILE: &str = "build-state.json";
const LOCK_FILE: &str = ".lock";

#[derive(Default)]
struct Request {
    output: PathBuf,
    namespace: String,
    resource_prefix: String,
    key_prefix: String,
    /// Logical name of the application's generated asset list; empty for none.
    shader_assets: String,
    /// Inputs must lie below one of these.
    roots: Vec<PathBuf>,
    /// Definitions below this directory are named by their path inside it.
    shader_root: Option<PathBuf>,
    effects: Vec<(PathBuf, Option<PathBuf>)>,
}

fn build_error(message: impl Into<String>) -> Box<dyn std::error::Error> {
    format!("{}", message.into()).into()
}

fn parse_request(path: &Path) -> Result<Request> {
    let text = fs::read_to_string(path)
        .map_err(|e| build_error(format!("Cannot read the build request {}: {e}", path.display())))?;
    let mut request = Request {
        namespace: "Doroti.Generated".into(),
        resource_prefix: "Doroti.Shaders.".into(),
        key_prefix: "shaders/".into(),
        ..Default::default()
    };
    for line in text.lines().map(str::trim).filter(|l| !l.is_empty()) {
        let (key, value) = line
            .split_once('=')
            .ok_or_else(|| build_error(format!("Malformed build request line: {line}")))?;
        match key {
            "output" => request.output = value.into(),
            "namespace" => request.namespace = value.into(),
            "resourcePrefix" => request.resource_prefix = value.into(),
            "keyPrefix" => request.key_prefix = value.into(),
            "shaderAssets" => request.shader_assets = value.into(),
            "root" => request.roots.push(value.into()),
            "shaderRoot" => request.shader_root = Some(value.into()),
            "effect" => {
                let (definition, source) = value.split_once('|').unwrap_or((value, ""));
                request.effects.push((
                    definition.into(),
                    (!source.is_empty()).then(|| source.into()),
                ));
            }
            _ => return Err(build_error(format!("Unknown build request key: {key}"))),
        }
    }
    if request.output.as_os_str().is_empty() || !request.output.is_absolute() {
        return Err(build_error("The build request needs an absolute output directory"));
    }
    if !request
        .namespace
        .split('.')
        .all(crate::definition::is_identifier)
    {
        return Err(build_error("The build request namespace is not a C# namespace"));
    }
    Ok(request)
}

struct Effect {
    inputs: Inputs,
    options: Options,
    key: String,
}

fn canonical(path: &Path, what: &str) -> Result<PathBuf> {
    fs::canonicalize(path)
        .map_err(|e| build_error(format!("Cannot resolve {what} {}: {e}", path.display())))
}

/// File name without `.effect.json`, or without the last extension.
fn definition_stem(path: &Path) -> String {
    let name = path
        .file_name()
        .map(|n| n.to_string_lossy().into_owned())
        .unwrap_or_default();
    match name.strip_suffix(".effect.json") {
        Some(stem) => stem.into(),
        None => Path::new(&name)
            .file_stem()
            .map(|s| s.to_string_lossy().into_owned())
            .unwrap_or(name),
    }
}

#[derive(serde::Serialize, serde::Deserialize, PartialEq)]
struct State {
    key: String,
    outputs: BTreeMap<String, String>,
}

fn read_state(directory: &Path) -> Option<State> {
    serde_json::from_slice(&fs::read(directory.join(STATE_FILE)).ok()?).ok()
}

/// The recorded outputs are all there, unchanged, and nothing else is.
fn intact(directory: &Path, state: &State) -> bool {
    let Ok(entries) = fs::read_dir(directory) else {
        return false;
    };
    let mut seen = 0;
    for entry in entries.flatten() {
        let name = entry.file_name().to_string_lossy().into_owned();
        if name == STATE_FILE {
            continue;
        }
        match (state.outputs.get(&name), fs::read(entry.path())) {
            (Some(expected), Ok(bytes)) if *expected == hash(&bytes) => seen += 1,
            _ => return false,
        }
    }
    seen == state.outputs.len()
}

fn is_link(path: &Path) -> bool {
    fs::symlink_metadata(path).is_ok_and(|m| m.file_type().is_symlink())
}

fn remove_tree(path: &Path) -> Result<()> {
    // A scanner or an editor may hold a file for a moment on Windows.
    let mut last = None;
    for attempt in 0..20 {
        match fs::remove_dir_all(path) {
            Ok(()) => return Ok(()),
            Err(e) if e.kind() == std::io::ErrorKind::NotFound => return Ok(()),
            Err(e) => last = Some(e),
        }
        std::thread::sleep(std::time::Duration::from_millis(25 * (attempt + 1)));
    }
    Err(build_error(format!(
        "Cannot remove {}: {}",
        path.display(),
        last.map(|e| e.to_string()).unwrap_or_default()
    )))
}

fn rename(from: &Path, to: &Path) -> Result<()> {
    let mut last = None;
    for attempt in 0..20 {
        match fs::rename(from, to) {
            Ok(()) => return Ok(()),
            Err(e) => last = Some(e),
        }
        std::thread::sleep(std::time::Duration::from_millis(25 * (attempt + 1)));
    }
    Err(build_error(format!(
        "Cannot move {} to {}: {}",
        from.display(),
        to.display(),
        last.map(|e| e.to_string()).unwrap_or_default()
    )))
}

/// Replaces a file only when its content differs. Returns whether it wrote.
fn write_if_changed(path: &Path, bytes: &[u8]) -> Result<bool> {
    if fs::read(path).is_ok_and(|existing| existing == bytes) {
        return Ok(false);
    }
    let temporary = path.with_extension("tmp");
    fs::write(&temporary, bytes)?;
    rename(&temporary, path)?;
    Ok(true)
}

fn tool_identity() -> String {
    // Size and time are enough to notice a rebuilt compiler without reading it.
    let identity = std::env::current_exe().ok().and_then(|exe| {
        let metadata = fs::metadata(&exe).ok()?;
        let modified = metadata
            .modified()
            .ok()?
            .duration_since(std::time::UNIX_EPOCH)
            .ok()?;
        Some(format!("{}:{}", metadata.len(), modified.as_nanos()))
    });
    identity.unwrap_or_default()
}

fn prepare(request: &Request) -> Result<Vec<Effect>> {
    let roots = request
        .roots
        .iter()
        .map(|root| canonical(root, "the input root"))
        .collect::<Result<Vec<_>>>()?;
    let shader_root = request
        .shader_root
        .as_ref()
        .and_then(|root| fs::canonicalize(root).ok());
    let tool = tool_identity();
    // The same definition may arrive from discovery and from an explicit item, in
    // either order: it is one effect, and the explicit source is the one it reads.
    let mut order: Vec<PathBuf> = Vec::new();
    let mut listed: BTreeMap<PathBuf, (PathBuf, Option<(PathBuf, PathBuf)>)> = BTreeMap::new();
    for (definition, source) in &request.effects {
        let definition_name = definition.to_string_lossy().into_owned();
        let located =
            |message: String| file_error("DOROTIWGSL006", &definition_name, message);
        let resolved = fs::canonicalize(definition)
            .map_err(|e| located(format!("Cannot resolve the definition: {e}")))?;
        let source = match source {
            Some(source) => Some((
                source.clone(),
                fs::canonicalize(source).map_err(|e| {
                    located(format!("Cannot resolve the source {}: {e}", source.display()))
                })?,
            )),
            None => None,
        };
        match listed.get_mut(&resolved) {
            None => {
                order.push(resolved.clone());
                listed.insert(resolved, (definition.clone(), source));
            }
            Some((_, previous)) => match (&previous, &source) {
                (Some((_, a)), Some((_, b))) if a != b => {
                    return Err(located(
                        "The definition is listed with two different WGSL sources".into(),
                    )
                    .into());
                }
                (None, Some(_)) => *previous = source,
                _ => {}
            },
        }
    }
    let mut effects = Vec::new();
    for resolved in order {
        let (definition, source) = &listed[&resolved];
        let source = source.as_ref().map(|(given, _)| given);
        let definition_name = definition.to_string_lossy().into_owned();
        let located =
            |message: String| file_error("DOROTIWGSL006", &definition_name, message);
        let inputs = crate::load(definition, source.map(|p| p.as_path()))?;
        if !roots.is_empty() {
            for path in std::iter::once(&resolved).chain(inputs.files.iter().map(|(p, _)| p)) {
                if !roots.iter().any(|root| path.starts_with(root)) {
                    return Err(located(format!(
                        "{} resolves outside the project's input roots",
                        path.display()
                    ))
                    .into());
                }
            }
        }
        let relative = shader_root
            .as_ref()
            .and_then(|root| resolved.parent()?.strip_prefix(root).ok())
            .map(|directory| {
                directory
                    .components()
                    .map(|c| c.as_os_str().to_string_lossy().into_owned())
                    .collect::<Vec<_>>()
            })
            .unwrap_or_default();
        let stem = definition_stem(&resolved);
        let mut parts = relative;
        parts.push(stem);
        let options = Options {
            namespace: request.namespace.clone(),
            resource_name: format!("{}{}.sksl", request.resource_prefix, parts.join(".")),
            asset_key: format!("{}{}.sksl", request.key_prefix, parts.join("/")),
        };
        let key = hash(
            serde_json::to_string(&serde_json::json!({
                "generation": GENERATION,
                "compiler": crate::COMPILER,
                "tool": tool,
                "definition": hash(&inputs.definition_bytes),
                "sources": inputs.files.iter().map(|(_, h)| h.clone()).collect::<Vec<_>>(),
                "namespace": options.namespace,
                "resourceName": options.resource_name,
                "assetKey": options.asset_key,
            }))?
            .as_bytes(),
        );
        effects.push(Effect {
            inputs,
            options,
            key,
        });
    }
    // Everything two effects could both claim is checked before anything is written.
    let mut claims: BTreeMap<String, &str> = BTreeMap::new();
    for effect in &effects {
        let definition = &effect.inputs.definition;
        let id = &definition.asset_id;
        if !crate::definition::is_identifier(id) {
            return Err(file_error(
                "DOROTIWGSL003",
                &effect.inputs.definition_path,
                "assetId must be a C# identifier using ASCII letters, digits and underscore",
            )
            .into());
        }
        let mut names = vec![format!("output directory {}", id.to_ascii_lowercase())];
        if !definition.gpu_backends.is_empty() {
            names.push(format!("C# type {id}Parameters"));
            names.push(format!("C# member Effects.{id}"));
        }
        if definition.skia.is_some() {
            names.push(format!("C# type {id}Shader"));
            names.push(format!(
                "resource {}",
                effect.options.resource_name.to_ascii_lowercase()
            ));
            match &definition.framework_id {
                Some(framework) => names.push(format!("framework shader {framework}")),
                None => names.push(format!("asset key {}", effect.options.asset_key)),
            }
        }
        for name in names {
            if let Some(other) = claims.insert(name.clone(), &effect.inputs.definition_path) {
                return Err(file_error(
                    "DOROTIWGSL006",
                    &effect.inputs.definition_path,
                    format!("The {name} is also produced by {other}"),
                )
                .into());
            }
        }
    }
    Ok(effects)
}

struct Summary {
    compiled: usize,
    current: usize,
    removed: usize,
}

/// What the output directory holds against what the request asks for.
struct Scan {
    /// Indices of effects whose outputs are missing, changed or made from other inputs.
    stale: Vec<usize>,
    current: usize,
    /// Directories of effects the project no longer has.
    orphans: Vec<PathBuf>,
}

fn scan(request: &Request, effects: &[Effect]) -> Result<Scan> {
    let output = &request.output;
    let mut stale = Vec::new();
    let mut current = 0;
    for (index, effect) in effects.iter().enumerate() {
        let directory = output.join(&effect.inputs.definition.asset_id);
        if is_link(&directory) {
            return Err(build_error(format!(
                "{} is a link; generated effects are only written to a real directory",
                directory.display()
            )));
        }
        match read_state(&directory) {
            Some(state) if state.key == effect.key && intact(&directory, &state) => current += 1,
            _ => stale.push(index),
        }
    }
    let wanted: BTreeSet<String> = effects
        .iter()
        .map(|e| e.inputs.definition.asset_id.to_ascii_lowercase())
        .collect();
    let mut orphans = Vec::new();
    if let Ok(entries) = fs::read_dir(output) {
        for entry in entries.flatten() {
            let name = entry.file_name().to_string_lossy().into_owned();
            if entry.path().is_dir()
                && !is_link(&entry.path())
                && !wanted.contains(&name.to_ascii_lowercase())
                && entry.path().join(STATE_FILE).is_file()
            {
                orphans.push(entry.path());
            }
        }
    }
    Ok(Scan {
        stale,
        current,
        orphans,
    })
}

/// The item list and the application's asset list for outputs that are in place.
fn listing(request: &Request, effects: &[Effect]) -> Result<(Vec<u8>, Option<Vec<u8>>)> {
    let output = &request.output;
    let mut lines = Vec::new();
    let mut resources = Vec::new();
    for effect in effects {
        let definition = &effect.inputs.definition;
        let directory = output.join(&definition.asset_id);
        if !definition.gpu_backends.is_empty() {
            lines.push(format!("compile|{}", directory.join(GPU_CS_FILE).display()));
        }
        if definition.skia.is_some() {
            let sksl = directory.join(SKSL_FILE);
            lines.push(format!("compile|{}", directory.join(SKIA_CS_FILE).display()));
            lines.push(format!(
                "resource|{}|{}",
                sksl.display(),
                effect.options.resource_name
            ));
            if definition.framework_id.is_none() {
                let bytes = fs::read(&sksl)?;
                resources.push(serde_json::json!({
                    "key": effect.options.asset_key,
                    "kind": "shader",
                    "embeddedResourceName": effect.options.resource_name,
                    "sha256": hash(&bytes),
                    "length": bytes.len(),
                }));
            }
        }
    }
    let assets = if !request.shader_assets.is_empty() && !resources.is_empty() {
        resources.sort_by_key(|r| r["key"].as_str().unwrap_or_default().to_string());
        let list = serde_json::json!({ "schemaVersion": ASSETS_SCHEMA, "resources": resources });
        lines.push(format!(
            "resource|{}|{}",
            output.join(ASSETS_FILE).display(),
            request.shader_assets
        ));
        Some(serde_json::to_vec_pretty(&list)?)
    } else {
        None
    };
    let mut text = lines.join("\n");
    if !text.is_empty() {
        text.push('\n');
    }
    Ok((text.into_bytes(), assets))
}

fn build(request: &Request) -> Result<Summary> {
    let output = &request.output;
    let items_path = output.join(ITEMS_FILE);
    let effects = prepare(request)?;
    // Leftovers of a run that was cancelled between its steps.
    for entry in fs::read_dir(output)?.flatten() {
        let name = entry.file_name().to_string_lossy().into_owned();
        if name.starts_with(".tmp-") || name.starts_with(".old-") {
            remove_tree(&entry.path())?;
        }
    }
    let Scan {
        stale,
        current,
        orphans,
    } = scan(request, &effects)?;
    // From here the earlier outputs no longer describe this build: withdraw the
    // list first, so that a failure or a cancellation cannot leave it in use.
    if (!stale.is_empty() || !orphans.is_empty()) && items_path.exists() {
        fs::remove_file(&items_path)?;
    }
    for &index in &stale {
        let effect = &effects[index];
        let id = &effect.inputs.definition.asset_id;
        let compiled = crate::compile(Command::Compile, &effect.inputs, &effect.options)?;
        let temporary = output.join(format!(".tmp-{id}"));
        remove_tree(&temporary)?;
        fs::create_dir_all(&temporary)?;
        let mut outputs = BTreeMap::new();
        for (name, bytes) in &compiled.files.0 {
            fs::write(temporary.join(name), bytes)?;
            outputs.insert(name.clone(), hash(bytes));
        }
        // Read back what the disk holds before it replaces the last good copy.
        for (name, expected) in &outputs {
            if hash(&fs::read(temporary.join(name))?) != *expected {
                return Err(build_error(format!("{name} of {id} was not written whole")));
            }
        }
        fs::write(
            temporary.join(STATE_FILE),
            serde_json::to_vec_pretty(&State {
                key: effect.key.clone(),
                outputs,
            })?,
        )?;
        let directory = output.join(id);
        if directory.exists() {
            let old = output.join(format!(".old-{id}"));
            rename(&directory, &old)?;
            rename(&temporary, &directory)?;
            remove_tree(&old)?;
        } else {
            rename(&temporary, &directory)?;
        }
    }
    // Only files the generator recorded are removed with an effect.
    for orphan in &orphans {
        if let Some(state) = read_state(orphan) {
            for name in state.outputs.keys() {
                let _ = fs::remove_file(orphan.join(name));
            }
        }
        let _ = fs::remove_file(orphan.join(STATE_FILE));
        if fs::remove_dir(orphan).is_err() {
            eprintln!(
                "doroti-wgsl : warning DOROTIWGSL007: {} holds files the compiler did not write and was left in place",
                orphan.display()
            );
        }
    }

    let (items, assets) = listing(request, &effects)?;
    let assets_path = output.join(ASSETS_FILE);
    match assets {
        Some(bytes) => {
            write_if_changed(&assets_path, &bytes)?;
        }
        None if assets_path.exists() => fs::remove_file(&assets_path)?,
        None => {}
    }
    // Written last: its presence says every file it names is complete.
    write_if_changed(&items_path, &items)?;
    Ok(Summary {
        compiled: stale.len(),
        current,
        removed: orphans.len(),
    })
}

/// Two item lists that name the same files under the same logical names. The build may
/// have been started from another spelling of the directory: on Windows `c:\` and
/// `C:\` are one place, and only the path of a line is compared without case there.
fn same_items(existing: &[u8], expected: &[u8]) -> bool {
    let lines = |bytes: &[u8]| {
        String::from_utf8_lossy(bytes)
            .lines()
            .map(|line| line.split('|').map(str::to_string).collect::<Vec<_>>())
            .collect::<Vec<_>>()
    };
    let (existing, expected) = (lines(existing), lines(expected));
    existing.len() == expected.len()
        && existing.iter().zip(&expected).all(|(a, b)| {
            a.len() == b.len()
                && a.iter().zip(b).enumerate().all(|(part, (x, y))| {
                    if part == 1 && cfg!(windows) {
                        x.eq_ignore_ascii_case(y)
                    } else {
                        x == y
                    }
                })
        })
}

fn request_of(argument: &str, command: &str) -> Result<Request> {
    let path = argument
        .strip_prefix('@')
        .ok_or_else(|| build_error(format!("{command} takes one @request-file argument")))?;
    parse_request(Path::new(path))
}

/// Says whether a build of this request would write anything, and writes nothing.
/// A project packed or published without building is held to its current sources.
pub fn check(argument: &str) -> Result<()> {
    let request = request_of(argument, "check")?;
    let effects = prepare(&request)?;
    let outdated = |path: &str, what: String| {
        file_error(
            "DOROTIWGSL008",
            path,
            format!("{what} Build the project again before it is packed or published without a build."),
        )
    };
    let found = scan(&request, &effects)?;
    if let Some(&index) = found.stale.first() {
        let effect = &effects[index];
        return Err(outdated(
            &effect.inputs.definition_path,
            format!(
                "The generated files of {} do not come from the current sources.",
                effect.inputs.definition.asset_id
            ),
        )
        .into());
    }
    let items_path = request.output.join(ITEMS_FILE);
    let items_name = plain(&items_path);
    if let Some(orphan) = found.orphans.first() {
        return Err(outdated(
            &items_name,
            format!(
                "{} was generated for an effect the project no longer has.",
                orphan.display()
            ),
        )
        .into());
    }
    let (items, assets) = listing(&request, &effects)?;
    let same = |path: &Path, expected: Option<&[u8]>| match (fs::read(path), expected) {
        (Ok(bytes), Some(expected)) => bytes == expected,
        (Err(_), None) => true,
        _ => false,
    };
    if !fs::read(&items_path).is_ok_and(|existing| same_items(&existing, &items))
        || !same(&request.output.join(ASSETS_FILE), assets.as_deref())
    {
        return Err(outdated(
            &items_name,
            "The list of generated effects does not match the project.".into(),
        )
        .into());
    }
    println!("doroti-wgsl: {} up to date", found.current);
    Ok(())
}

pub fn run(argument: &str) -> Result<()> {
    let request = request_of(argument, "build")?;
    fs::create_dir_all(&request.output)?;
    // Two builds of one project share this directory; the second waits and then
    // finds the first one's work current.
    let lock = fs::OpenOptions::new()
        .create(true)
        .truncate(false)
        .write(true)
        .open(request.output.join(LOCK_FILE))?;
    lock.lock()?;
    let result = build(&request);
    if result.is_err() {
        let _ = fs::remove_file(request.output.join(ITEMS_FILE));
    }
    let _ = lock.unlock();
    let summary = result?;
    println!(
        "doroti-wgsl: {} compiled, {} up to date, {} removed",
        summary.compiled, summary.current, summary.removed
    );
    Ok(())
}

/// Prints every file the given schema 2 definitions read, one absolute path per
/// line, without compiling anything.
pub fn inputs(definitions: &[String]) -> Result<()> {
    let mut seen = BTreeSet::new();
    for definition in definitions {
        let path = Path::new(definition);
        let loaded = crate::load(path, None)?;
        for file in std::iter::once(canonical(path, "the definition")?)
            .chain(loaded.files.into_iter().map(|(p, _)| p))
        {
            if seen.insert(file.clone()) {
                println!("{}", plain(&file));
            }
        }
    }
    Ok(())
}

/// Windows canonical paths carry a `\\?\` prefix that other tools do not expect.
fn plain(path: &Path) -> String {
    let text = path.to_string_lossy();
    text.strip_prefix(r"\\?\").unwrap_or(&text).to_string()
}
