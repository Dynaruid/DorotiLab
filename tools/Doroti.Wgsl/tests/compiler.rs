//! The compiler from its command line, on the fixtures beside this file.
use std::{
    collections::BTreeMap,
    fs,
    path::{Path, PathBuf},
    time::SystemTime,
};

fn fixtures() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR")).join("tests/fixtures")
}

/// A fresh directory below Cargo's temporary directory for one test.
fn scratch(name: &str) -> PathBuf {
    let directory = Path::new(env!("CARGO_TARGET_TMPDIR")).join(name);
    let _ = fs::remove_dir_all(&directory);
    fs::create_dir_all(&directory).unwrap();
    directory
}

fn text(path: &Path) -> String {
    path.to_string_lossy().into_owned()
}

fn run(args: &[&str]) -> Result<(), String> {
    doroti_wgsl::run(args.iter().map(|a| a.to_string()).collect()).map_err(|e| e.to_string())
}

fn sha256(path: &Path) -> String {
    doroti_wgsl::hash(&fs::read(path).unwrap())
}

fn json(path: &Path) -> serde_json::Value {
    serde_json::from_slice(&fs::read(path).unwrap()).unwrap()
}

fn compile_fixture(name: &str, output: &Path) {
    run(&[
        "compile",
        &text(&fixtures().join(format!("{name}.effect.json"))),
        &text(output),
    ])
    .unwrap();
}

/// Writes one effect into a scratch directory and returns its definition path.
fn effect(directory: &Path, name: &str, definition: &str, source: &str) -> PathBuf {
    fs::write(directory.join(format!("{name}.wgsl")), source).unwrap();
    let path = directory.join(format!("{name}.effect.json"));
    fs::write(&path, definition).unwrap();
    path
}

fn skia_definition(asset: &str, source: &str, entry: &str, usage: &str, children: &str) -> String {
    format!(
        r#"{{"schema":2,"assetId":"{asset}","source":"{source}","requiredBackends":["skia-runtime"],"skia":{{"entryPoint":"{entry}","usage":"{usage}","children":[{children}]}}}}"#
    )
}

/// Both `validate` and `compile` must refuse; returns the compile message.
fn rejected(directory: &Path, definition: &Path) -> String {
    let output = directory.join("rejected-output");
    let validated = run(&["validate", &text(definition), &text(&output)]).unwrap_err();
    let compiled = run(&["compile", &text(definition), &text(&output)]).unwrap_err();
    assert_eq!(validated, compiled, "validate and compile disagree");
    assert!(!output.exists(), "a rejected effect wrote output");
    compiled
}

#[test]
fn schema_1_output_is_unchanged() {
    // Hashes recorded from doroti-wgsl 0.1.0, before Skia output existed. Two were
    // recorded from 0.2.0 instead: 0.1.0 carried the WebGL2 vertex stage as hand-written
    // GLSL, and it is now written from the engine's WGSL (see the test below). The C#
    // file embeds that stage and differs from 0.1.0 in those bytes alone.
    let expected = [
        ("Parameters.g.cs", "46b9b1e6771dbe26414d7f49cb50293e95b526758123f353c6e8d9cc3e130511"),
        ("vertex.glsl", "0ea24daeee0be2fb3f857e551d6a96f07834bcec284c46dc38844d1e8ffdadc5"),
        ("fragment.glsl", "bf0408f8e76f7540e2107eb7d34f987ae00903906e4c6ef2802215384b3f41ee"),
        ("fragment.metal", "6dc7fd3eb45816566698abf20634cf3825291548852537ce918acb1019ac46ac"),
        ("fragment.spv", "2a2db62765d13ec0e739f47fa905429aea380e0124de9d0730843ba79e5ea9af"),
        ("fragment.wgsl", "be09acca4b99c19cb4fce634d2e0abec0f397cc608f954a8779904c095cd2e55"),
        ("vertex.metal", "c299f36106f83590b32a352bf15ba68d9b30b8c5a93ca0fcbd3501946a62400c"),
        ("vertex.spv", "db850ddd0bc6bcb2a9425e7d79fdb31d356ac4003ffa738a9d5bac6a7caa97fe"),
        ("vertex.wgsl", "87df7a428460e48c063e75b3e4b92fae1b65bc7b7cce283df1b396b430b0a1fb"),
        ("webgl2-bindings.json", "68ed5fc3eff76a7d68c2f576ff11390d304e79d5f8abb3fb686c1b87bd38cf8f"),
    ];
    let output = scratch("schema-1");
    run(&[
        "compile",
        &text(&fixtures().join("legacy.wgsl")),
        &text(&fixtures().join("legacy.effect.json")),
        &text(&output),
    ])
    .unwrap();
    for (file, hash) in expected {
        assert_eq!(sha256(&output.join(file)), hash, "{file}");
    }
    let manifest = json(&output.join("manifest.json"));
    assert_eq!(manifest["schema"], 1);
    assert_eq!(manifest["uniformSize"], 96);
    assert_eq!(manifest["inputMipLevels"], 3);
    assert_eq!(manifest["variants"].as_array().unwrap().len(), 4);
    assert!(manifest.get("skia").is_none() && manifest.get("requiredBackends").is_none());
    assert_eq!(fs::read_dir(&output).unwrap().count(), expected.len() + 1);
}

/// Every statement of a GLSL `main`, with spaces removed.
fn glsl_statements(glsl: &str) -> Vec<String> {
    let body = &glsl[glsl.find("void main()").expect("no main")..];
    body.split(|c| c == ';' || c == '{' || c == '}')
        .map(|part| part.split_whitespace().collect::<String>())
        .filter(|part| !part.is_empty())
        .collect()
}

#[test]
fn webgl2_vertex_comes_from_the_engine_wgsl() {
    let output = scratch("gl-vertex");
    compile_fixture("mixed", &output);
    let vertex = fs::read_to_string(output.join("vertex.glsl")).unwrap();
    let fragment = fs::read_to_string(output.join("fragment.glsl")).unwrap();
    assert!(vertex.starts_with("#version 300 es\n"), "{vertex}");

    // The one varying has the same name, type and interpolation on both sides of the link.
    let varying = |text: &str, direction: &str| -> Vec<String> {
        text.lines()
            .filter(|line| line.contains("_vs2fs_"))
            .filter(|line| line.split_whitespace().any(|word| word == direction))
            .map(|line| line.replace(&format!(" {direction} "), " "))
            .collect()
    };
    let written = varying(&vertex, "out");
    assert_eq!(written, ["smooth vec2 _vs2fs_location0;"], "{vertex}");
    assert_eq!(written, varying(&fragment, "in"), "{fragment}");

    // Three vertices from the vertex index alone: no attribute, no buffer.
    assert!(vertex.contains("uint(gl_VertexID)"), "{vertex}");
    assert!(!vertex.contains("layout(location") && !vertex.lines().any(|line| line.trim_start().starts_with("in ")), "{vertex}");

    // WGSL puts uv (0, 0) at the top of clip space; OpenGL's clip space has Y the other
    // way, so the stage ends by negating Y. That is what puts uv (0, 0) on row 0 of the
    // texture an effect draws into, where the hand-written stage had it (uv * 2 - 1).
    let statements = glsl_statements(&vertex);
    assert!(statements.iter().any(|s| s.contains("uv*vec2(2.0,-2.0))+vec2(-1.0,1.0)")), "{statements:?}");
    let flip = statements.iter().position(|s| s.starts_with("gl_Position.yz=vec2(-gl_Position.y,")).expect("no Y flip");
    let assigned = statements.iter().position(|s| s.starts_with("gl_Position=")).expect("no position");
    assert!(assigned < flip, "{statements:?}");
    assert_eq!(statements.iter().filter(|s| s.contains("-gl_Position.y")).count(), 1, "{statements:?}");

    // One vertex stage serves every effect: it does not depend on the fragment source.
    let other = scratch("gl-vertex-legacy");
    run(&[
        "compile",
        &text(&fixtures().join("legacy.wgsl")),
        &text(&fixtures().join("legacy.effect.json")),
        &text(&other),
    ])
    .unwrap();
    assert_eq!(sha256(&other.join("vertex.glsl")), sha256(&output.join("vertex.glsl")));
}

/// The engine's own WGSL, kept in files beside the code that uses it.
#[test]
fn engine_wgsl_files_are_valid() {
    let repository = Path::new(env!("CARGO_MANIFEST_DIR")).join("../..");
    let mipmap = repository.join("packages/platforms/web/Doroti.Host.Web/Web/engine/mipmap.wgsl");
    let cases = [
        (Path::new(env!("CARGO_MANIFEST_DIR")).join("engine/fullscreen.vertex.wgsl"), vec![("main", naga::ShaderStage::Vertex)]),
        (mipmap, vec![("vs", naga::ShaderStage::Vertex), ("fs", naga::ShaderStage::Fragment)]),
    ];
    for (path, entries) in cases {
        let source = fs::read_to_string(&path).unwrap_or_else(|e| panic!("{}: {e}", path.display()));
        let module = naga::front::wgsl::parse_str(&source).unwrap_or_else(|e| panic!("{}: {}", path.display(), e.emit_to_string(&source)));
        naga::valid::Validator::new(naga::valid::ValidationFlags::all(), naga::valid::Capabilities::empty())
            .validate(&module)
            .unwrap_or_else(|e| panic!("{}: {e:?}", path.display()));
        let found: Vec<_> = module.entry_points.iter().map(|e| (e.name.as_str(), e.stage)).collect();
        assert_eq!(found, entries, "{}", path.display());
    }
}

#[test]
fn paint_without_children() {
    let output = scratch("aurora");
    compile_fixture("aurora", &output);
    let files: Vec<_> = fs::read_dir(&output)
        .unwrap()
        .map(|e| e.unwrap().file_name().to_string_lossy().into_owned())
        .collect();
    assert_eq!(files.len(), 3, "a Skia-only effect has no GPU variants: {files:?}");
    let sksl = fs::read_to_string(output.join("effect.sksl")).unwrap();
    assert!(sksl.starts_with("uniform float2 uSize;\nuniform float uPhase;\n"));
    assert!(!sksl.contains("uniform shader"));
    assert!(sksl.ends_with("half4 main(float2 p){return half4(_f0(p));}\n"));
    let skia = &json(&output.join("manifest.json"))["skia"];
    assert_eq!(skia["floatCount"], 3);
    assert_eq!(skia["usage"], "paint");
    assert_eq!(skia["sha256"], sha256(&output.join("effect.sksl")));
    let code = fs::read_to_string(output.join("Skia.g.cs")).unwrap();
    assert!(code.contains("internal static class AuroraShader"));
    assert!(code.contains("public const string AssetKey = \"shaders/aurora.sksl\";"));
    assert!(code.contains(
        "SetUSize(global::Doroti.Ui.FragmentShader shader, double x, double y) { shader.setFloat(0, x); shader.setFloat(1, y); }"
    ));
    assert!(code.contains(
        "SetUPhase(global::Doroti.Ui.FragmentShader shader, double value) => shader.setFloat(2, value);"
    ));
    assert!(code.contains("fromAsset(AssetKey, Uniforms, Samplers)") && !code.contains("FrameworkId"));
}

#[test]
fn filter_keeps_wgsl_padding_apart_from_skia_floats() {
    let output = scratch("padded");
    compile_fixture("padded_filter", &output);
    let skia = &json(&output.join("manifest.json"))["skia"];
    let layout: Vec<_> = skia["uniforms"]
        .as_array()
        .unwrap()
        .iter()
        .map(|u| {
            (
                u["name"].as_str().unwrap().to_string(),
                u["type"].as_str().unwrap().to_string(),
                u["wgslOffset"].as_u64().unwrap(),
                u["floatOffset"].as_u64().unwrap(),
            )
        })
        .collect();
    assert_eq!(
        layout,
        [
            ("size".into(), "float2".into(), 0, 0),
            ("tint".into(), "float3".into(), 16, 2),
            ("shift".into(), "float2".into(), 32, 5),
            ("gain".into(), "float".into(), 40, 7),
        ]
    );
    assert_eq!(skia["floatCount"], 8);
    assert_eq!(skia["wgslSize"], 48);
    let code = fs::read_to_string(output.join("Skia.g.cs")).unwrap();
    // The runtime fills a filter's size and binds its first child.
    assert!(!code.contains("SetSize(") && !code.contains("SetSource("));
    assert!(code.contains("public const int SizeIndex = 0;"));
    assert!(code.contains("{ shader.setFloat(2, x); shader.setFloat(3, y); shader.setFloat(4, z); }"));
    assert!(code.contains("SetGain(global::Doroti.Ui.FragmentShader shader, double value) => shader.setFloat(7, value);"));
    let sksl = fs::read_to_string(output.join("effect.sksl")).unwrap();
    assert!(sksl.contains("float4(source.eval("));
    // The function from the common file is part of the same module.
    assert!(sksl.matches("float4 _f").count() == 2);
}

#[test]
fn two_children_keep_their_order() {
    let output = scratch("two-children");
    compile_fixture("two_children", &output);
    let sksl = fs::read_to_string(output.join("effect.sksl")).unwrap();
    let lower = sksl.find("uniform shader lower;").unwrap();
    let upper = sksl.find("uniform shader upper;").unwrap();
    assert!(lower < upper);
    assert!(sksl.contains("lower.eval(") && sksl.contains("upper.eval("));
    let code = fs::read_to_string(output.join("Skia.g.cs")).unwrap();
    assert!(code.contains("public const int LowerChild = 0;"));
    assert!(code.contains("public const int UpperChild = 1;"));
    assert!(code.contains("SetUpper(global::Doroti.Ui.FragmentShader shader, global::Doroti.Ui.Image image) => shader.setImageSampler(1, image);"));
    assert!(!code.contains("SetLower("));
}

#[test]
fn mixed_targets_share_one_kernel() {
    let output = scratch("mixed");
    compile_fixture("mixed", &output);
    for file in [
        "fragment.spv",
        "fragment.wgsl",
        "fragment.glsl",
        "fragment.metal",
        "webgl2-bindings.json",
        "Parameters.g.cs",
        "effect.sksl",
        "Skia.g.cs",
    ] {
        assert!(output.join(file).is_file(), "{file}");
    }
    let manifest = json(&output.join("manifest.json"));
    assert_eq!(manifest["entryPoint"], "fs_main");
    assert_eq!(manifest["skia"]["entryPoint"], "mixed_kernel");
    assert_eq!(manifest["variants"].as_array().unwrap().len(), 4);
    assert_eq!(manifest["requiredBackends"].as_array().unwrap().len(), 5);
    // The GPU serializer keeps WGSL offsets; the Skia binding counts floats.
    let gpu = fs::read_to_string(output.join("Parameters.g.cs")).unwrap();
    assert!(gpu.contains("public float p_gain { get => global::System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(global::System.MemoryExtensions.AsSpan(_data, 28))"));
    assert!(gpu.contains("GpuEffectInputFilter.Linear"));
    let skia = fs::read_to_string(output.join("Skia.g.cs")).unwrap();
    assert!(skia.contains("SetGain(global::Doroti.Ui.FragmentShader shader, double value) => shader.setFloat(5, value);"));
    // The loop keeps its constant bounds, and the common function is shared.
    let sksl = fs::read_to_string(output.join("effect.sksl")).unwrap();
    assert!(sksl.contains("for(int _i1=-1;_i1<=1;++_i1){"));
    // The WebGPU variant is the assembled module, common file first.
    let wgsl = fs::read_to_string(output.join("fragment.wgsl")).unwrap();
    assert!(wgsl.starts_with("// Shared by the fixtures"));

    // A fragment entry point that goes its own way is a second kernel.
    let directory = scratch("mixed-split");
    let source = fs::read_to_string(fixtures().join("mixed.wgsl"))
        .unwrap()
        .replace("return mixed_kernel(uv * vec2f(frame.size));", "return vec4f(uv, 0.0, 1.0);");
    fs::copy(fixtures().join("tint_common.wgsl"), directory.join("tint_common.wgsl")).unwrap();
    let definition = effect(
        &directory,
        "mixed",
        &fs::read_to_string(fixtures().join("mixed.effect.json")).unwrap(),
        &source,
    );
    let message = rejected(&directory, &definition);
    assert!(message.contains("[skia-runtime]") && message.contains("one effect has one kernel"), "{message}");
}

#[test]
fn line_endings_do_not_change_schema_2_output() {
    let lf = scratch("endings-lf");
    compile_fixture("padded_filter", &lf);
    let directory = scratch("endings-crlf");
    for file in ["padded_filter.wgsl", "tint_common.wgsl", "padded_filter.effect.json"] {
        let content = fs::read_to_string(fixtures().join(file)).unwrap();
        // The definition is hashed as written; only WGSL is normalized.
        let content = if file.ends_with(".wgsl") {
            content.replace('\n', "\r\n")
        } else {
            content
        };
        fs::write(directory.join(file), content).unwrap();
    }
    let crlf = directory.join("out");
    run(&["compile", &text(&directory.join("padded_filter.effect.json")), &text(&crlf)]).unwrap();
    for file in ["effect.sksl", "Skia.g.cs", "manifest.json"] {
        assert_eq!(fs::read(lf.join(file)).unwrap(), fs::read(crlf.join(file)).unwrap(), "{file}");
    }
}

#[test]
fn errors_name_the_file_the_place_and_the_target() {
    let directory = scratch("diagnostics");
    // An error in a common file is reported there, not at a line of the assembled module.
    fs::write(
        directory.join("shared.wgsl"),
        "// one\n// two\nfn halve(x: f32) -> f32 {\n    return x % 2.0;\n}\n",
    )
    .unwrap();
    let definition = effect(
        &directory,
        "uses_shared",
        r#"{"schema":2,"assetId":"UsesShared","source":"uses_shared.wgsl","common":["shared.wgsl"],"requiredBackends":["skia-runtime"],"skia":{"entryPoint":"paint","usage":"paint"}}"#,
        "fn paint(p: vec2f) -> vec4f {\n    return vec4f(halve(p.x));\n}\n",
    );
    let message = rejected(&directory, &definition);
    assert!(message.contains("shared.wgsl(4,12): error DOROTIWGSL004: [skia-runtime]"), "{message}");
    assert!(message.contains("Unsupported SkSL operator %"), "{message}");

    // A parse error in the source keeps its own line although a common file precedes it.
    fs::write(directory.join("shared.wgsl"), "fn halve(x: f32) -> f32 { return x; }\n").unwrap();
    fs::write(
        directory.join("uses_shared.wgsl"),
        "fn paint(p: vec2f) -> vec4f {\n    return vec4f(halve(p.x))\n}\n",
    )
    .unwrap();
    let message = rejected(&directory, &definition);
    assert!(message.contains("uses_shared.wgsl(3,1): error DOROTIWGSL002:"), "{message}");

    // A validation error is located as well.
    fs::write(
        directory.join("uses_shared.wgsl"),
        "fn paint(p: vec2f) -> vec4f {\n    return vec3f(halve(p.x));\n}\n",
    )
    .unwrap();
    let message = rejected(&directory, &definition);
    assert!(message.contains("uses_shared.wgsl(") && message.contains("error DOROTIWGSL002:"), "{message}");
}

#[test]
fn invalid_skia_effects_are_rejected() {
    let directory = scratch("invalid");
    let header = "struct Params { size: vec2f, gain: f32 }\n@group(1) @binding(0) var<uniform> params: Params;\n@group(0) @binding(0) var image: texture_2d<f32>;\n@group(0) @binding(1) var image_sampler: sampler;\n";
    let sample = "fn sample_image(point: vec2f) -> vec4f { return textureSampleLevel(image, image_sampler, point, 0.0); }\n";
    let child = r#"{"name":"image","sample":"sample_image"}"#;
    let kernel = "fn filter_image(p: vec2f) -> vec4f { return sample_image(p) * params.gain; }\n";
    let case = |name: &str, definition: String, source: String, expected: &[&str]| {
        let path = effect(&directory, name, &definition, &source);
        let message = rejected(&directory, &path);
        for part in expected {
            assert!(message.contains(part), "{name}: expected '{part}' in: {message}");
        }
    };
    let filter = |asset: &str, source: &str, children: &str| {
        skia_definition(asset, source, "filter_image", "image-filter", children)
    };

    // Children.
    case(
        "wrong_child_name",
        filter("A", "wrong_child_name.wgsl", r#"{"name":"picture","sample":"sample_image"}"#),
        format!("{header}{sample}{kernel}"),
        &["[skia-runtime]", "Expected child 0 'picture'"],
    );
    case(
        "missing_sample_function",
        filter("A", "missing_sample_function.wgsl", r#"{"name":"image","sample":"sample_other"}"#),
        format!("{header}{sample}{kernel}"),
        &["[skia-runtime]", "'sample_other'"],
    );
    case(
        "tinted_child",
        filter("A", "tinted_child.wgsl", child),
        format!("{header}fn sample_image(point: vec2f) -> vec4f {{ return textureSampleLevel(image, image_sampler, point, 0.0) * 0.5; }}\n{kernel}"),
        &["tinted_child.wgsl(5,", "unmodified level-zero sample"],
    );
    case(
        "unused_child",
        filter("A", "unused_child.wgsl", child),
        format!("{header}{sample}fn filter_image(p: vec2f) -> vec4f {{ return vec4f(params.gain); }}\n"),
        &["Child 'image' is never sampled"],
    );
    case(
        "second_child_binding",
        filter("A", "second_child_binding.wgsl", &format!(r#"{child},{{"name":"other","sample":"sample_other"}}"#)),
        format!("{header}@group(0) @binding(2) var other: texture_2d<f32>;\n{sample}fn sample_other(point: vec2f) -> vec4f {{ return textureSampleLevel(other, image_sampler, point, 0.0); }}\nfn filter_image(p: vec2f) -> vec4f {{ return sample_image(p) + sample_other(p) * params.gain; }}\n"),
        &["Unexpected resource 'other' at @group(0) @binding(2)"],
    );
    case(
        "sampling_outside_child",
        filter("A", "sampling_outside_child.wgsl", child),
        format!("{header}{sample}fn filter_image(p: vec2f) -> vec4f {{ return sample_image(p) + textureSampleLevel(image, image_sampler, p, 0.0); }}\n"),
        &["outside a child sample function"],
    );
    case(
        "filter_without_child",
        filter("A", "filter_without_child.wgsl", ""),
        format!("{header}{sample}{kernel}"),
        &["DOROTIWGSL003", "image-filter needs children[0]"],
    );

    // Entry points.
    case(
        "missing_entry",
        skia_definition("A", "missing_entry.wgsl", "absent", "paint", ""),
        "fn paint(p: vec2f) -> vec4f { return vec4f(p, 0.0, 1.0); }\n".into(),
        &["skia.entryPoint names the WGSL function 'absent'"],
    );
    case(
        "wrong_signature",
        skia_definition("A", "wrong_signature.wgsl", "paint", "paint", ""),
        "fn paint(p: vec3f) -> vec4f { return vec4f(p, 1.0); }\n".into(),
        &["wrong_signature.wgsl(1,", "Expected fn paint(point: vec2f) -> vec4f"],
    );
    case(
        "gpu_entry_missing",
        r#"{"schema":2,"assetId":"A","entryPoint":"fs_absent","source":"gpu_entry_missing.wgsl","requiredBackends":["webgpu-fragment"]}"#.into(),
        "@fragment fn fs_main(@location(0) uv: vec2<f32>) -> @location(0) vec4<f32> { return vec4<f32>(uv, 0.0, 1.0); }\n".into(),
        &["[webgpu-fragment]", "entryPoint is absent"],
    );
    case(
        "skia_needs_section",
        r#"{"schema":2,"assetId":"A","source":"skia_needs_section.wgsl","requiredBackends":["skia-runtime"]}"#.into(),
        "fn paint(p: vec2f) -> vec4f { return vec4f(p, 0.0, 1.0); }\n".into(),
        &["DOROTIWGSL003", "skia section"],
    );
    case(
        "schema_1_cannot_ask_for_skia",
        r#"{"schema":1,"assetId":"A","entryPoint":"fs_main","source":"schema_1_cannot_ask_for_skia.wgsl","requiredBackends":["skia-runtime"]}"#.into(),
        "fn paint(p: vec2f) -> vec4f { return vec4f(p, 0.0, 1.0); }\n".into(),
        &["DOROTIWGSL003", "needs schema 2"],
    );

    // Reserved bindings.
    case(
        "uniform_at_reserved_binding",
        skia_definition("A", "uniform_at_reserved_binding.wgsl", "paint", "paint", ""),
        "struct Params { gain: f32 }\n@group(0) @binding(2) var<uniform> params: Params;\nfn paint(p: vec2f) -> vec4f { return vec4f(params.gain); }\n".into(),
        &["uniform_at_reserved_binding.wgsl(2,", "Unexpected resource 'params' at @group(0) @binding(2)"],
    );
    case(
        "second_uniform_block",
        skia_definition("A", "second_uniform_block.wgsl", "paint", "paint", ""),
        "struct Params { gain: f32 }\n@group(1) @binding(0) var<uniform> params: Params;\n@group(1) @binding(1) var<uniform> more: Params;\nfn paint(p: vec2f) -> vec4f { return vec4f(params.gain + more.gain); }\n".into(),
        &["second_uniform_block.wgsl(3,", "Unexpected resource 'more' at @group(1) @binding(1)"],
    );
    case(
        "gpu_second_input",
        r#"{"schema":2,"assetId":"A","entryPoint":"fs_main","source":"gpu_second_input.wgsl","requiredBackends":["vulkan-fragment"]}"#.into(),
        "@group(0) @binding(0) var a: texture_2d<f32>;\n@group(0) @binding(1) var s: sampler;\n@group(0) @binding(3) var b: texture_2d<f32>;\n@fragment fn fs_main(@location(0) uv: vec2<f32>) -> @location(0) vec4<f32> { return textureSample(a, s, uv) + textureSample(b, s, uv); }\n".into(),
        &["gpu_second_input.wgsl(3,", "[vulkan-fragment]", "@group(0) @binding(3)"],
    );
    case(
        "filter_size_first",
        filter("A", "filter_size_first.wgsl", child),
        format!("struct Params {{ gain: f32, size: vec2f }}\n@group(1) @binding(0) var<uniform> params: Params;\n@group(0) @binding(0) var image: texture_2d<f32>;\n@group(0) @binding(1) var image_sampler: sampler;\n{sample}{kernel}"),
        &["starts with a vec2f"],
    );
    case(
        "integer_parameter",
        skia_definition("A", "integer_parameter.wgsl", "paint", "paint", ""),
        "struct Params { count: i32 }\n@group(1) @binding(0) var<uniform> params: Params;\nfn paint(p: vec2f) -> vec4f { return vec4f(f32(params.count)); }\n".into(),
        &["Skia parameter 'count' must be an f32 scalar, vector or square matrix"],
    );
    case(
        "reserved_parameter_name",
        skia_definition("A", "reserved_parameter_name.wgsl", "paint", "paint", ""),
        "struct Params { mix: f32 }\n@group(1) @binding(0) var<uniform> params: Params;\nfn paint(p: vec2f) -> vec4f { return vec4f(params.mix); }\n".into(),
        &["Parameter 'mix' cannot be declared in SkSL"],
    );

    // Operations Skia's runtime effects cannot express are refused, never dropped.
    let paint = |body: &str| format!("fn paint(p: vec2f) -> vec4f {{\n{body}\n}}\n");
    for (name, body, expected) in [
        ("modulo", "    return vec4f(p.x % 3.0);", "Unsupported SkSL operator %"),
        ("derivative", "    return vec4f(dpdx(p.x));", "Unsupported SkSL derivative"),
        ("unsigned", "    let n = u32(p.x);\n    return vec4f(f32(n));", "Unsupported SkSL"),
        ("bitwise", "    let n = i32(p.x) & 3;\n    return vec4f(f32(n));", "Unsupported SkSL operator And"),
        ("while_loop", "    var x = p.x;\n    while (x > 1.0) { x *= 0.5; }\n    return vec4f(x);", "Unsupported SkSL loop"),
        ("unbounded_for", "    var s = 0.0;\n    for (var i = 0; i < i32(p.x); i++) { s += 1.0; }\n    return vec4f(s);", "Unsupported SkSL loop"),
        ("counter_assigned", "    var s = 0.0;\n    for (var i = 0; i < 8; i++) { i += 1; s += 1.0; }\n    return vec4f(s);", "Unsupported SkSL loop"),
        ("switch", "    var s = 0.0;\n    switch (i32(p.x)) { case 0 { s = 1.0; } default { s = 2.0; } }\n    return vec4f(s);", "Unsupported SkSL switch"),
        ("discard", "    if (p.x < 0.0) { discard; }\n    return vec4f(1.0);", "Unsupported SkSL discard"),
        ("dynamic_index", "    let v = vec4f(p, 0.0, 1.0);\n    return vec4f(v[i32(p.x)]);", "Unsupported SkSL dynamic index"),
        ("vector_select", "    return select(vec4f(0.0), vec4f(1.0), vec4<bool>(p.x > 0.0, p.y > 0.0, true, false));", "Unsupported SkSL component-wise select"),
        ("round", "    return vec4f(round(p.x));", "Unsupported SkSL math function Round"),
    ] {
        case(
            name,
            skia_definition("A", &format!("{name}.wgsl"), "paint", "paint", ""),
            paint(body),
            &[&format!("{name}.wgsl("), "error DOROTIWGSL004: [skia-runtime]", expected],
        );
    }
}

#[test]
fn definition_and_source_must_agree() {
    let directory = scratch("source-conflict");
    let definition = effect(
        &directory,
        "one",
        &skia_definition("One", "one.wgsl", "paint", "paint", ""),
        "fn paint(p: vec2f) -> vec4f { return vec4f(p, 0.0, 1.0); }\n",
    );
    let other = directory.join("other.wgsl");
    fs::copy(directory.join("one.wgsl"), &other).unwrap();
    let output = directory.join("out");
    let message = run(&["compile", &text(&other), &text(&definition), &text(&output)]).unwrap_err();
    assert!(message.contains("DOROTIWGSL003") && message.contains("is not the WGSL file"), "{message}");
    assert!(!output.exists());
    // The file the definition names is accepted in the four-argument form.
    run(&["compile", &text(&directory.join("one.wgsl")), &text(&definition), &text(&output)]).unwrap();
    // A source outside the definition's directory cannot be named at all.
    let escaped = effect(
        &directory,
        "escape",
        &skia_definition("Escape", "../escape.wgsl", "paint", "paint", ""),
        "fn paint(p: vec2f) -> vec4f { return vec4f(1.0); }\n",
    );
    let message = rejected(&directory, &escaped);
    assert!(message.contains("a path below the definition's directory"), "{message}");
}

// --- project builds -------------------------------------------------------

struct Project {
    root: PathBuf,
    shaders: PathBuf,
    output: PathBuf,
    request: PathBuf,
}

impl Project {
    fn new(name: &str) -> Self {
        let root = scratch(name);
        let shaders = root.join("assets/shaders");
        fs::create_dir_all(&shaders).unwrap();
        let output = root.join("obj/gpu-effects");
        let request = root.join("obj/effects.rsp");
        Self {
            root,
            shaders,
            output,
            request,
        }
    }

    fn add(&self, name: &str) {
        for file in [format!("{name}.wgsl"), format!("{name}.effect.json")] {
            fs::copy(fixtures().join(&file), self.shaders.join(&file)).unwrap();
        }
    }

    fn build(&self, extra: &[String]) -> Result<(), String> {
        self.command("build", extra)
    }

    /// Whether a build would write anything; writes nothing itself.
    fn check(&self) -> Result<(), String> {
        self.command("check", &[])
    }

    fn command(&self, command: &str, extra: &[String]) -> Result<(), String> {
        let mut definitions: Vec<_> = fs::read_dir(&self.shaders)
            .unwrap()
            .map(|e| e.unwrap().path())
            .filter(|p| p.to_string_lossy().ends_with(".effect.json"))
            .collect();
        definitions.sort();
        let mut lines = vec![
            format!("output={}", text(&self.output)),
            "namespace=Sample.Generated".to_string(),
            "resourcePrefix=Sample.Shaders.".to_string(),
            "keyPrefix=shaders/".to_string(),
            "shaderAssets=Doroti.Generated.ShaderAssets.json".to_string(),
            format!("root={}", text(&self.root)),
            format!("shaderRoot={}", text(&self.shaders)),
        ];
        lines.extend(definitions.iter().map(|d| format!("effect={}", text(d))));
        lines.extend(extra.iter().cloned());
        fs::create_dir_all(self.request.parent().unwrap()).unwrap();
        fs::write(&self.request, lines.join("\n")).unwrap();
        run(&[command, &format!("@{}", text(&self.request))])
    }

    /// Every generated file with its modification time.
    fn snapshot(&self) -> BTreeMap<String, SystemTime> {
        let mut files = BTreeMap::new();
        let mut pending = vec![self.output.clone()];
        while let Some(directory) = pending.pop() {
            for entry in fs::read_dir(&directory).unwrap().flatten() {
                let path = entry.path();
                if path.is_dir() {
                    pending.push(path);
                } else if entry.file_name() != ".lock" {
                    files.insert(
                        text(path.strip_prefix(&self.output).unwrap()).replace('\\', "/"),
                        entry.metadata().unwrap().modified().unwrap(),
                    );
                }
            }
        }
        files
    }

    fn items(&self) -> Vec<String> {
        fs::read_to_string(self.output.join("effects.items"))
            .unwrap()
            .lines()
            .map(|l| l.replace('\\', "/"))
            .collect()
    }
}

/// Names of the files whose time changed, or that appeared or disappeared.
fn changed(before: &BTreeMap<String, SystemTime>, after: &BTreeMap<String, SystemTime>) -> Vec<String> {
    let mut names: Vec<_> = before
        .iter()
        .filter(|(name, time)| after.get(*name) != Some(time))
        .map(|(name, _)| name.clone())
        .chain(after.keys().filter(|n| !before.contains_key(*n)).cloned())
        .collect();
    names.sort();
    names.dedup();
    names
}

fn tick() {
    // File times must be able to tell two builds apart.
    std::thread::sleep(std::time::Duration::from_millis(30));
}

#[test]
fn build_writes_nothing_for_unchanged_inputs() {
    let project = Project::new("build-incremental");
    for name in ["aurora", "padded_filter", "two_children", "mixed"] {
        project.add(name);
    }
    fs::copy(fixtures().join("tint_common.wgsl"), project.shaders.join("tint_common.wgsl")).unwrap();
    project.build(&[]).unwrap();
    let first = project.snapshot();
    let items = project.items();
    assert!(items.iter().any(|l| l.starts_with("compile|") && l.ends_with("/Aurora/Skia.g.cs")));
    assert!(items.iter().any(|l| l.starts_with("compile|") && l.ends_with("/Mixed/Parameters.g.cs")));
    assert!(items.iter().any(|l| l.starts_with("resource|") && l.ends_with("/PaddedFilter/effect.sksl|Sample.Shaders.padded_filter.sksl")));
    assert!(items.iter().any(|l| l.ends_with("/shader-assets.json|Doroti.Generated.ShaderAssets.json")));
    let assets = json(&project.output.join("shader-assets.json"));
    assert_eq!(assets["schemaVersion"], "doroti.generated-shader-assets/v1");
    let keys: Vec<_> = assets["resources"]
        .as_array()
        .unwrap()
        .iter()
        .map(|r| r["key"].as_str().unwrap())
        .collect();
    assert_eq!(keys, ["shaders/aurora.sksl", "shaders/mixed.sksl", "shaders/padded_filter.sksl", "shaders/two_children.sksl"]);
    let aurora = &assets["resources"][0];
    assert_eq!(aurora["sha256"], sha256(&project.output.join("Aurora/effect.sksl")));
    assert_eq!(aurora["length"], fs::metadata(project.output.join("Aurora/effect.sksl")).unwrap().len());
    assert_eq!(aurora["embeddedResourceName"], "Sample.Shaders.aurora.sksl");
    let code = fs::read_to_string(project.output.join("Aurora/Skia.g.cs")).unwrap();
    assert!(code.contains("namespace Sample.Generated;"));

    // Same inputs: no compilation and no file is written.
    tick();
    project.build(&[]).unwrap();
    assert_eq!(changed(&first, &project.snapshot()), Vec::<String>::new());

    // One source: only its effect.
    tick();
    let aurora_source = project.shaders.join("aurora.wgsl");
    fs::write(&aurora_source, fs::read_to_string(&aurora_source).unwrap().replace("0.35 + 0.35", "0.25 + 0.5")).unwrap();
    project.build(&[]).unwrap();
    let second = project.snapshot();
    let touched = changed(&first, &second);
    assert!(touched.iter().all(|n| n.starts_with("Aurora/") || n == "shader-assets.json" || n == "effects.items"), "{touched:?}");
    assert!(touched.contains(&"Aurora/effect.sksl".to_string()) && touched.contains(&"shader-assets.json".to_string()));

    // A shared file: exactly the effects that read it.
    tick();
    let common = project.shaders.join("tint_common.wgsl");
    fs::write(&common, fs::read_to_string(&common).unwrap().replace("* gain", "* gain * 1.0")).unwrap();
    project.build(&[]).unwrap();
    let third = project.snapshot();
    let touched = changed(&second, &third);
    assert!(touched.iter().any(|n| n.starts_with("PaddedFilter/")) && touched.iter().any(|n| n.starts_with("Mixed/")));
    assert!(!touched.iter().any(|n| n.starts_with("Aurora/") || n.starts_with("TwoChildren/")), "{touched:?}");

    // A definition: its effect, although the WGSL is the same.
    tick();
    let definition = project.shaders.join("two_children.effect.json");
    fs::write(&definition, fs::read_to_string(&definition).unwrap().replace("\"schema\": 2,", "\"schema\": 2, ")).unwrap();
    project.build(&[]).unwrap();
    let fourth = project.snapshot();
    let touched = changed(&third, &fourth);
    assert!(touched.iter().any(|n| n == "TwoChildren/Skia.g.cs") && touched.iter().all(|n| n.starts_with("TwoChildren/") || n == "effects.items"), "{touched:?}");

    // A missing or altered output is noticed and only that effect is rebuilt.
    tick();
    fs::remove_file(project.output.join("Mixed/fragment.spv")).unwrap();
    fs::write(project.output.join("PaddedFilter/effect.sksl"), "tampered").unwrap();
    project.build(&[]).unwrap();
    let fifth = project.snapshot();
    let touched = changed(&fourth, &fifth);
    assert!(touched.iter().any(|n| n == "Mixed/fragment.spv") && touched.iter().any(|n| n == "PaddedFilter/effect.sksl"));
    assert!(!touched.iter().any(|n| n.starts_with("Aurora/") || n.starts_with("TwoChildren/")), "{touched:?}");
    assert_ne!(fs::read_to_string(project.output.join("PaddedFilter/effect.sksl")).unwrap(), "tampered");

    // A naming option is part of the key.
    tick();
    project.build(&["namespace=Other.Generated".to_string()]).unwrap();
    assert!(fs::read_to_string(project.output.join("Aurora/Skia.g.cs")).unwrap().contains("namespace Other.Generated;"));
}

#[test]
fn build_removes_what_it_no_longer_makes() {
    let project = Project::new("build-removal");
    project.add("aurora");
    project.add("two_children");
    project.build(&[]).unwrap();
    assert!(project.output.join("TwoChildren/effect.sksl").is_file());

    // A file the compiler did not write survives its effect's removal.
    fs::write(project.output.join("TwoChildren/notes.txt"), "mine").unwrap();
    fs::remove_file(project.shaders.join("two_children.effect.json")).unwrap();
    project.build(&[]).unwrap();
    assert!(!project.output.join("TwoChildren/effect.sksl").exists());
    assert!(project.output.join("TwoChildren/notes.txt").is_file());
    assert!(!project.items().iter().any(|l| l.contains("TwoChildren")));
    let assets = json(&project.output.join("shader-assets.json"));
    assert_eq!(assets["resources"].as_array().unwrap().len(), 1);

    // Renaming the asset moves its directory.
    let definition = project.shaders.join("aurora.effect.json");
    fs::write(&definition, fs::read_to_string(&definition).unwrap().replace("\"Aurora\"", "\"Dawn\"")).unwrap();
    project.build(&[]).unwrap();
    assert!(!project.output.join("Aurora").exists() && project.output.join("Dawn/Skia.g.cs").is_file());

    // The last effect goes, and so do the lists.
    fs::remove_file(&definition).unwrap();
    project.build(&[]).unwrap();
    assert!(!project.output.join("Dawn").exists());
    assert!(!project.output.join("shader-assets.json").exists());
    assert_eq!(project.items(), Vec::<String>::new());
}

#[test]
fn failed_build_leaves_nothing_to_reuse() {
    let project = Project::new("build-failure");
    project.add("aurora");
    project.add("two_children");
    project.build(&[]).unwrap();
    let good = fs::read(project.output.join("Aurora/effect.sksl")).unwrap();

    let source = project.shaders.join("aurora.wgsl");
    let original = fs::read_to_string(&source).unwrap();
    fs::write(&source, original.replace("return vec4f", "return vec3f")).unwrap();
    let message = project.build(&[]).unwrap_err();
    assert!(message.contains("aurora.wgsl(") && message.contains("DOROTIWGSL002"), "{message}");
    // The last good copy is still on disk, but the list that would hand it to the
    // build is gone, and no temporary directory is left.
    assert!(!project.output.join("effects.items").exists());
    assert_eq!(fs::read(project.output.join("Aurora/effect.sksl")).unwrap(), good);
    assert!(!fs::read_dir(&project.output).unwrap().flatten().any(|e| e.file_name().to_string_lossy().starts_with(".tmp-")));

    // A second failing run does not resurrect it either.
    assert!(project.build(&[]).is_err());
    assert!(!project.output.join("effects.items").exists());

    // Fixed: the list is back and the untouched effect was not rewritten.
    let before = project.snapshot();
    tick();
    fs::write(&source, original.replace("0.35 + 0.35", "0.3 + 0.4")).unwrap();
    project.build(&[]).unwrap();
    let touched = changed(&before, &project.snapshot());
    assert!(touched.contains(&"effects.items".to_string()) && touched.contains(&"Aurora/effect.sksl".to_string()));
    assert!(!touched.iter().any(|n| n.starts_with("TwoChildren/")), "{touched:?}");

    // A run cancelled between its steps leaves a temporary directory; the next clears it.
    fs::create_dir_all(project.output.join(".tmp-Aurora")).unwrap();
    fs::write(project.output.join(".tmp-Aurora/effect.sksl"), "partial").unwrap();
    project.build(&[]).unwrap();
    assert!(!project.output.join(".tmp-Aurora").exists());
}

#[test]
fn check_holds_outputs_to_the_current_sources() {
    let project = Project::new("build-check");
    project.add("aurora");
    project.add("two_children");
    // Nothing generated yet.
    assert!(project.check().unwrap_err().contains("DOROTIWGSL008"));
    assert!(!project.output.join("Aurora").exists(), "check must not generate");
    project.build(&[]).unwrap();
    let built = project.snapshot();
    project.check().unwrap();

    // A changed source, a changed output, a removed effect and a new one are each
    // reported against the file to look at, and nothing is written.
    let source = project.shaders.join("aurora.wgsl");
    let original = fs::read_to_string(&source).unwrap();
    fs::write(&source, original.replace("0.35 + 0.35", "0.3 + 0.4")).unwrap();
    let message = project.check().unwrap_err();
    assert!(message.contains("aurora.effect.json(1,1): error DOROTIWGSL008") && message.contains("Aurora"), "{message}");
    fs::write(&source, &original).unwrap();
    project.check().unwrap();

    let sksl = project.output.join("TwoChildren/effect.sksl");
    let good = fs::read(&sksl).unwrap();
    fs::write(&sksl, "tampered").unwrap();
    assert!(project.check().unwrap_err().contains("two_children.effect.json(1,1): error DOROTIWGSL008"));
    fs::write(&sksl, &good).unwrap();
    project.check().unwrap();

    let definition = project.shaders.join("two_children.effect.json");
    let kept = fs::read(&definition).unwrap();
    fs::remove_file(&definition).unwrap();
    assert!(project.check().unwrap_err().contains("no longer has"));
    fs::write(&definition, &kept).unwrap();
    project.check().unwrap();

    project.add("padded_filter");
    fs::copy(fixtures().join("tint_common.wgsl"), project.shaders.join("tint_common.wgsl")).unwrap();
    assert!(project.check().unwrap_err().contains("padded_filter.effect.json(1,1): error DOROTIWGSL008"));
    for file in ["padded_filter.wgsl", "padded_filter.effect.json", "tint_common.wgsl"] {
        fs::remove_file(project.shaders.join(file)).unwrap();
    }

    let items = project.output.join("effects.items");
    let list = fs::read(&items).unwrap();
    // A build started from another spelling of the same directory left its paths so.
    if cfg!(windows) {
        let other: String = String::from_utf8(list.clone())
            .unwrap()
            .lines()
            .map(|line| {
                let mut parts: Vec<String> = line.split('|').map(str::to_string).collect();
                parts[1] = parts[1].to_uppercase();
                parts.join("|") + "\n"
            })
            .collect();
        assert_ne!(other.as_bytes(), list);
        fs::write(&items, &other).unwrap();
        project.check().unwrap();
    }
    // Another logical name is another list, whatever the platform.
    fs::write(&items, String::from_utf8(list.clone()).unwrap().replace("Sample.Shaders.aurora.sksl", "sample.shaders.aurora.sksl")).unwrap();
    assert!(project.check().unwrap_err().contains("effects.items(1,1): error DOROTIWGSL008"));
    fs::remove_file(&items).unwrap();
    assert!(project.check().unwrap_err().contains("effects.items(1,1): error DOROTIWGSL008"));
    fs::write(&items, &list).unwrap();
    project.check().unwrap();
    // Only the files this test rewrote itself have a new time.
    let touched = changed(&built, &project.snapshot());
    assert!(touched.iter().all(|n| n == "TwoChildren/effect.sksl" || n == "effects.items"), "{touched:?}");
}

#[test]
fn explicit_and_discovered_listings_are_one_effect() {
    // A schema 1 definition names no source: the explicit listing supplies it, whether
    // it comes before or after the definition found by discovery.
    for (name, explicit_first) in [("build-listing-a", true), ("build-listing-b", false)] {
        let project = Project::new(name);
        project.add("legacy");
        let definition = text(&project.shaders.join("legacy.effect.json"));
        let explicit = format!("effect={definition}|{}", text(&project.shaders.join("legacy.wgsl")));
        let mut lines = vec![
            format!("output={}", text(&project.output)),
            format!("root={}", text(&project.root)),
        ];
        let discovered = format!("effect={definition}");
        lines.extend(if explicit_first { [explicit, discovered] } else { [discovered, explicit] });
        fs::create_dir_all(project.request.parent().unwrap()).unwrap();
        fs::write(&project.request, lines.join("\n")).unwrap();
        run(&["build", &format!("@{}", text(&project.request))]).unwrap();
        let items = project.items();
        assert_eq!(items.len(), 1, "{items:?}");
        assert!(items[0].ends_with("/Parameters.g.cs"));
    }
}

#[test]
fn build_rejects_conflicts_before_writing() {
    let project = Project::new("build-conflicts");
    project.add("aurora");
    // A second definition with the same asset id.
    let sub = project.shaders.join("sub");
    fs::create_dir_all(&sub).unwrap();
    fs::copy(fixtures().join("aurora.wgsl"), sub.join("aurora.wgsl")).unwrap();
    fs::copy(fixtures().join("aurora.effect.json"), sub.join("aurora.effect.json")).unwrap();
    let nested = format!("effect={}", text(&sub.join("aurora.effect.json")));
    let message = project.build(&[nested.clone()]).unwrap_err();
    assert!(message.contains("DOROTIWGSL006") && message.contains("is also produced by"), "{message}");
    assert!(!project.output.join("Aurora").exists() && !project.output.join("effects.items").exists());

    // With its own id it is a second effect, keyed by its directory.
    let definition = sub.join("aurora.effect.json");
    fs::write(&definition, fs::read_to_string(&definition).unwrap().replace("\"Aurora\"", "\"SubAurora\"")).unwrap();
    project.build(&[nested.clone()]).unwrap();
    let assets = json(&project.output.join("shader-assets.json"));
    assert_eq!(assets["resources"][1]["key"], "shaders/sub/aurora.sksl");
    assert_eq!(assets["resources"][1]["embeddedResourceName"], "Sample.Shaders.sub.aurora.sksl");

    // The same definition listed twice is one effect.
    let again = format!("effect={}", text(&project.shaders.join("aurora.effect.json")));
    project.build(&[nested.clone(), again]).unwrap();
    assert_eq!(project.items().iter().filter(|l| l.ends_with("/Aurora/Skia.g.cs")).count(), 1);

    // An input outside the project's roots is refused.
    let outside = scratch("build-conflicts-outside");
    fs::copy(fixtures().join("aurora.wgsl"), outside.join("aurora.wgsl")).unwrap();
    fs::write(
        outside.join("aurora.effect.json"),
        fs::read_to_string(fixtures().join("aurora.effect.json")).unwrap().replace("\"Aurora\"", "\"Outside\""),
    )
    .unwrap();
    let message = project
        .build(&[format!("effect={}", text(&outside.join("aurora.effect.json")))])
        .unwrap_err();
    assert!(message.contains("resolves outside the project's input roots"), "{message}");
    assert!(!project.output.join("Outside").exists());
}

#[test]
fn parallel_builds_of_one_project_agree() {
    let project = Project::new("build-parallel");
    for name in ["aurora", "padded_filter", "two_children"] {
        project.add(name);
    }
    fs::copy(fixtures().join("tint_common.wgsl"), project.shaders.join("tint_common.wgsl")).unwrap();
    project.build(&[]).unwrap();
    let expected = project.items();
    // Make every effect stale, then let several builds race for the directory.
    for name in ["Aurora", "PaddedFilter", "TwoChildren"] {
        fs::remove_file(project.output.join(name).join("effect.sksl")).unwrap();
    }
    let request = format!("@{}", text(&project.request));
    let workers: Vec<_> = (0..6)
        .map(|_| {
            let request = request.clone();
            std::thread::spawn(move || run(&["build", &request]))
        })
        .collect();
    for worker in workers {
        worker.join().unwrap().unwrap();
    }
    assert_eq!(project.items(), expected);
    for name in ["Aurora", "PaddedFilter", "TwoChildren"] {
        assert!(project.output.join(name).join("effect.sksl").is_file());
    }
    assert!(!fs::read_dir(&project.output).unwrap().flatten().any(|e| {
        let name = e.file_name().to_string_lossy().into_owned();
        name.starts_with(".tmp-") || name.starts_with(".old-")
    }));
}

#[test]
fn inputs_lists_every_file_without_compiling() {
    let listed = std::process::Command::new(env!("CARGO_BIN_EXE_doroti-wgsl"))
        .arg("inputs")
        .arg(fixtures().join("mixed.effect.json"))
        .output()
        .unwrap();
    assert!(listed.status.success());
    let lines: Vec<_> = String::from_utf8(listed.stdout)
        .unwrap()
        .lines()
        .map(|l| l.replace('\\', "/"))
        .collect();
    assert_eq!(lines.len(), 3);
    assert!(lines[0].ends_with("/mixed.effect.json"));
    assert!(lines[1].ends_with("/tint_common.wgsl"));
    assert!(lines[2].ends_with("/mixed.wgsl"));
}

#[test]
fn command_line_reports_canonical_errors() {
    let directory = scratch("cli");
    let definition = effect(
        &directory,
        "bad",
        &skia_definition("Bad", "bad.wgsl", "paint", "paint", ""),
        "fn paint(p: vec2f) -> vec4f {\n    return vec4f(p.x % 2.0);\n}\n",
    );
    let output = std::process::Command::new(env!("CARGO_BIN_EXE_doroti-wgsl"))
        .args(["compile", &text(&definition), &text(&directory.join("out"))])
        .output()
        .unwrap();
    assert_eq!(output.status.code(), Some(1));
    let stderr = String::from_utf8(output.stderr).unwrap();
    assert!(stderr.contains("bad.wgsl(2,18): error DOROTIWGSL004: [skia-runtime] Unsupported SkSL operator %"), "{stderr}");
    let version = std::process::Command::new(env!("CARGO_BIN_EXE_doroti-wgsl"))
        .arg("--version")
        .output()
        .unwrap();
    assert!(String::from_utf8(version.stdout).unwrap().starts_with("doroti-wgsl/"));
    let usage = std::process::Command::new(env!("CARGO_BIN_EXE_doroti-wgsl")).output().unwrap();
    assert_eq!(usage.status.code(), Some(1));
    assert!(String::from_utf8(usage.stderr).unwrap().contains("error DOROTIWGSL001: Usage:"));
}

#[test]
fn third_party_notices_name_every_locked_crate() {
    // The file ships beside the binary in Doroti.App.Sdk; notices.py writes it.
    let root = Path::new(env!("CARGO_MANIFEST_DIR"));
    let notices = fs::read_to_string(root.join("THIRD-PARTY-NOTICES.txt")).unwrap();
    let lock = fs::read_to_string(root.join("Cargo.lock")).unwrap();
    let mut crates = 0;
    let mut name = None;
    for line in lock.lines() {
        if let Some(value) = line.strip_prefix("name = ") {
            name = Some(value.trim_matches('"').to_string());
        } else if let (Some(value), Some(package)) = (line.strip_prefix("version = "), name.take()) {
            if package == "doroti-wgsl" {
                continue;
            }
            let entry = format!("\n{package} {} | ", value.trim_matches('"'));
            assert!(notices.contains(&entry), "THIRD-PARTY-NOTICES.txt lacks {entry:?}: run python tools/Doroti.Wgsl/notices.py");
            crates += 1;
        }
    }
    assert!(crates > 10);
    assert_eq!(notices.matches(" | ").count() / 2, crates, "the notices list a crate Cargo.lock no longer has");
}
