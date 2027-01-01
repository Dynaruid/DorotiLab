//! Standalone GPU effects: the fragment ABI, the four language variants and the
//! C# parameter serializer. Schema 1 output is kept byte for byte.
use crate::definition::Definition;
use crate::diag::{Result, SourceMap};
use crate::{Files, hash};
use naga::{AddressSpace, ShaderStage, TypeInner};
use serde::Serialize;

/// The engine's full-screen triangle, shared by every effect.
const VERTEX: &str = include_str!("../engine/fullscreen.vertex.wgsl");

#[derive(Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Field {
    pub name: String,
    pub offset: u32,
    pub scalar: String,
}

fn fields(
    module: &naga::Module,
    ty: naga::Handle<naga::Type>,
    prefix: &str,
    base: u32,
    layout: &naga::proc::Layouter,
    result: &mut Vec<Field>,
) -> Result<()> {
    if result.len() > 4096 {
        return Err("Uniform exceeds the serializer field limit".into());
    }
    let scalar_name = |scalar: naga::Scalar| -> Result<String> {
        if scalar.width != 4 {
            return Err("Only 32-bit uniform scalars are supported".into());
        }
        Ok(match scalar.kind {
            naga::ScalarKind::Float => "f32",
            naga::ScalarKind::Sint => "i32",
            naga::ScalarKind::Uint => "u32",
            _ => return Err("Unsupported uniform scalar".into()),
        }
        .into())
    };
    match &module.types[ty].inner {
        TypeInner::Scalar(s) => result.push(Field {
            name: prefix.into(),
            offset: base,
            scalar: scalar_name(*s)?,
        }),
        TypeInner::Vector { size, scalar } => {
            for i in 0..*size as u32 {
                result.push(Field {
                    name: format!("{prefix}_{i}"),
                    offset: base + i * 4,
                    scalar: scalar_name(*scalar)?,
                });
            }
        }
        TypeInner::Matrix {
            columns,
            rows,
            scalar,
        } => {
            let stride = layout[ty].size / *columns as u32;
            for column in 0..*columns as u32 {
                for row in 0..*rows as u32 {
                    result.push(Field {
                        name: format!("{prefix}_{column}_{row}"),
                        offset: base + column * stride + row * 4,
                        scalar: scalar_name(*scalar)?,
                    });
                }
            }
        }
        TypeInner::Array {
            base: element,
            size: naga::ArraySize::Constant(count),
            stride,
        } => {
            if count.get() > 4096 {
                return Err("Uniform array exceeds the serializer field limit".into());
            }
            for i in 0..count.get() {
                fields(
                    module,
                    *element,
                    &format!("{prefix}_{i}"),
                    base + i * stride,
                    layout,
                    result,
                )?;
            }
        }
        TypeInner::Struct { members, .. } => {
            for (i, member) in members.iter().enumerate() {
                let name = member.name.clone().unwrap_or(format!("field{i}"));
                fields(
                    module,
                    member.ty,
                    &format!("{prefix}_{name}"),
                    base + member.offset,
                    layout,
                    result,
                )?;
            }
        }
        _ => return Err("Uniform type cannot be serialized by ABI 1".into()),
    }
    Ok(())
}

/// What the fragment ABI check learns about a module.
pub struct Reflection {
    pub entry: usize,
    pub uniform_fields: Vec<Field>,
    pub uniform_size: u32,
    pub resources: Vec<serde_json::Value>,
}

/// Checks the fragment entry point, the reserved bindings and the uniform block.
pub fn reflect(
    module: &naga::Module,
    layout: &naga::proc::Layouter,
    definition: &Definition,
    map: &SourceMap,
) -> Result<Reflection> {
    let target = definition.gpu_backends[0].as_str();
    // Schema 1 keeps its unlocated messages; schema 2 names the file, place and target.
    let located = definition.schema != 1;
    let fail = |span: naga::Span, message: String| -> Box<dyn std::error::Error> {
        if located {
            Box::new(map.at(span, "DOROTIWGSL005", Some(target), message))
        } else {
            message.into()
        }
    };
    let entry_name = definition.entry_point.as_deref().unwrap_or_default();
    let entry = module
        .entry_points
        .iter()
        .position(|ep| ep.name == entry_name)
        .ok_or_else(|| {
            fail(
                naga::Span::UNDEFINED,
                "Definition entryPoint is absent from the WGSL module".into(),
            )
        })?;
    let ep = &module.entry_points[entry];
    // An entry point has no span of its own in the module.
    let whole = naga::Span::UNDEFINED;
    if ep.stage != ShaderStage::Fragment {
        return Err(fail(
            whole,
            "ABI 1 currently requires a fragment entry point".into(),
        ));
    }
    if ep.function.arguments.len() != 1
        || !matches!(
            &ep.function.arguments[0].binding,
            Some(naga::Binding::Location { location: 0, .. })
        )
        || !matches!(
            module.types[ep.function.arguments[0].ty].inner,
            TypeInner::Vector {
                size: naga::VectorSize::Bi,
                scalar: naga::Scalar {
                    kind: naga::ScalarKind::Float,
                    width: 4
                }
            }
        )
    {
        return Err(fail(
            whole,
            "Fragment ABI requires a single @location(0) vec2<f32> UV argument".into(),
        ));
    }
    let result = ep
        .function
        .result
        .as_ref()
        .ok_or_else(|| fail(whole, "Fragment output is missing".into()))?;
    if !matches!(
        &result.binding,
        Some(naga::Binding::Location { location: 0, .. })
    ) || !matches!(
        module.types[result.ty].inner,
        TypeInner::Vector {
            size: naga::VectorSize::Quad,
            scalar: naga::Scalar {
                kind: naga::ScalarKind::Float,
                width: 4
            }
        }
    ) {
        return Err(fail(
            whole,
            "Fragment ABI requires @location(0) vec4<f32> output".into(),
        ));
    }
    let mut uniform_fields = Vec::new();
    let mut uniform_size = 0;
    let mut resources = Vec::new();
    for (handle, global) in module.global_variables.iter() {
        if let Some(binding) = &global.binding {
            let allowed = match (
                binding.group,
                binding.binding,
                &module.types[global.ty].inner,
                global.space,
            ) {
                (
                    0,
                    0,
                    TypeInner::Image {
                        dim: naga::ImageDimension::D2,
                        arrayed: false,
                        class:
                            naga::ImageClass::Sampled {
                                kind: naga::ScalarKind::Float,
                                multi: false,
                            },
                    },
                    AddressSpace::Handle,
                ) => true,
                (0, 1, TypeInner::Sampler { comparison: false }, AddressSpace::Handle) => true,
                (0, 2, TypeInner::Struct { span: 32, members }, AddressSpace::Uniform) => {
                    let expected = [
                        (0, 2, naga::ScalarKind::Uint),
                        (8, 2, naga::ScalarKind::Uint),
                        (16, 2, naga::ScalarKind::Float),
                        (24, 1, naga::ScalarKind::Float),
                        (28, 1, naga::ScalarKind::Float),
                    ];
                    members.len() == expected.len()
                        && members
                            .iter()
                            .zip(expected)
                            .all(|(member, (offset, count, kind))| {
                                member.offset == offset
                                    && match module.types[member.ty].inner {
                                        TypeInner::Scalar(s) => {
                                            count == 1 && s.width == 4 && s.kind == kind
                                        }
                                        TypeInner::Vector { size, scalar } => {
                                            size as u32 == count
                                                && scalar.width == 4
                                                && scalar.kind == kind
                                        }
                                        _ => false,
                                    }
                            })
                }
                (1, 0, TypeInner::Struct { .. }, AddressSpace::Uniform) => {
                    uniform_size = layout[global.ty].size;
                    fields(module, global.ty, "p", 0, layout, &mut uniform_fields)?;
                    true
                }
                _ => false,
            };
            if !allowed {
                return Err(fail(
                    module.global_variables.get_span(handle),
                    format!(
                        "Invalid reserved/resource binding @group({}) @binding({})",
                        binding.group, binding.binding
                    ),
                ));
            }
            resources.push(
                serde_json::json!({"group": binding.group, "binding": binding.binding,
                "size": layout[global.ty].size, "name": global.name }),
            );
        }
    }
    let mut names = std::collections::HashSet::new();
    if uniform_fields.len() > 4096 || !uniform_fields.iter().all(|f| names.insert(&f.name)) {
        return Err(
            "Uniform exceeds serializer limits or has ambiguous flattened field names".into(),
        );
    }
    Ok(Reflection {
        entry,
        uniform_fields,
        uniform_size,
        resources,
    })
}

/// The WebGL2 vertex stage, written from the same WGSL as the other three targets.
///
/// The backend's defaults are the ones the fragment stage is written with, so the
/// varying keeps one name on both sides of the link. They also turn clip space from
/// WebGPU's to OpenGL's: Y is negated, which puts `uv` (0, 0) on the first row of a
/// texture that is drawn into, as the hand-written stage this replaces did.
fn gl_vertex(module: &naga::Module, info: &naga::valid::ModuleInfo) -> Result<String> {
    let mut text = String::new();
    let options = naga::back::glsl::Options {
        version: naga::back::glsl::Version::Embedded {
            version: 300,
            is_webgl: true,
        },
        ..Default::default()
    };
    let pipeline = naga::back::glsl::PipelineOptions {
        shader_stage: ShaderStage::Vertex,
        entry_point: "main".into(),
        multiview: None,
    };
    naga::back::glsl::Writer::new(
        &mut text,
        module,
        info,
        &options,
        &pipeline,
        naga::proc::BoundsCheckPolicies::default(),
    )?
    .write()?;
    Ok(text)
}

/// Writes the vertex and fragment variants and returns their manifest entries.
pub fn emit(
    module: &naga::Module,
    info: &naga::valid::ModuleInfo,
    layout: &naga::proc::Layouter,
    source: &str,
    reflection: &Reflection,
    definition: &Definition,
    map: &SourceMap,
    files: &mut Files,
) -> Result<Vec<serde_json::Value>> {
    let ep = &module.entry_points[reflection.entry];
    // A checkout with CRLF line endings must not change the packaged vertex text.
    let vertex = VERTEX.replace("\r\n", "\n");
    let vertex_module = naga::front::wgsl::parse_str(&vertex)?;
    let vertex_info = naga::valid::Validator::new(
        naga::valid::ValidationFlags::all(),
        naga::valid::Capabilities::empty(),
    )
    .validate(&vertex_module)?;
    let vertex_spv = naga::back::spv::write_vec(
        &vertex_module,
        &vertex_info,
        &Default::default(),
        Some(&naga::back::spv::PipelineOptions {
            shader_stage: ShaderStage::Vertex,
            entry_point: "main".into(),
        }),
    )?
    .into_iter()
    .flat_map(u32::to_le_bytes)
    .collect::<Vec<_>>();
    files.put("vertex.spv", vertex_spv);
    files.put("vertex.glsl", gl_vertex(&vertex_module, &vertex_info)?.into_bytes());
    files.put("vertex.wgsl", vertex.as_bytes().to_vec());
    let (metal_vertex, _) = naga::back::msl::write_string(
        &vertex_module,
        &vertex_info,
        &naga::back::msl::Options {
            fake_missing_bindings: false,
            ..Default::default()
        },
        &Default::default(),
    )?;
    files.put("vertex.metal", metal_vertex.into_bytes());
    let mut variants = Vec::new();
    for profile in &definition.gpu_backends {
        let mut backend_entry = ep.name.clone();
        let backend = |e: &dyn std::fmt::Display| -> Box<dyn std::error::Error> {
            if definition.schema == 1 {
                e.to_string().into()
            } else {
                Box::new(crate::diag::Diagnostic {
                    code: "DOROTIWGSL005",
                    file: map.main_path().to_string(),
                    line: 1,
                    column: 1,
                    target: Some(profile.clone()),
                    message: e.to_string(),
                    notes: Vec::new(),
                })
            }
        };
        let (filename, bytes) = match profile.as_str() {
            "vulkan-fragment" => {
                let options = naga::back::spv::Options {
                    lang_version: (1, 3),
                    ..Default::default()
                };
                let pipeline = naga::back::spv::PipelineOptions {
                    shader_stage: ep.stage,
                    entry_point: ep.name.clone(),
                };
                let words = naga::back::spv::write_vec(module, info, &options, Some(&pipeline))
                    .map_err(|e| backend(&e))?;
                (
                    "fragment.spv",
                    words
                        .into_iter()
                        .flat_map(u32::to_le_bytes)
                        .collect::<Vec<_>>(),
                )
            }
            "webgpu-fragment" => ("fragment.wgsl", source.as_bytes().to_vec()),
            "webgl2-fragment" => {
                let mut text = String::new();
                let options = naga::back::glsl::Options {
                    version: naga::back::glsl::Version::Embedded {
                        version: 300,
                        is_webgl: true,
                    },
                    ..Default::default()
                };
                let pipeline = naga::back::glsl::PipelineOptions {
                    shader_stage: ep.stage,
                    entry_point: ep.name.clone(),
                    multiview: None,
                };
                let reflected = naga::back::glsl::Writer::new(
                    &mut text,
                    module,
                    info,
                    &options,
                    &pipeline,
                    naga::proc::BoundsCheckPolicies::default(),
                )
                .map_err(|e| backend(&e))?
                .write()
                .map_err(|e| backend(&e))?;
                let binding = |h: naga::Handle<naga::GlobalVariable>| {
                    module.global_variables[h]
                        .binding
                        .as_ref()
                        .map(|b| serde_json::json!({ "group": b.group, "binding": b.binding }))
                };
                backend_entry = "main".into();
                let mut mapping: Vec<_> = reflected
                    .texture_mapping
                    .iter()
                    .map(|(name, mapping)| {
                        serde_json::json!({ "name": name, "texture": binding(mapping.texture),
                        "sampler": mapping.sampler.and_then(binding) })
                    })
                    .collect();
                let mut uniforms: Vec<_> = reflected.uniforms.iter().map(|(handle, name)| -> Result<_> {
                    let mut members = Vec::new();
                    fields(module, module.global_variables[*handle].ty, "p", 0, layout, &mut members)?;
                    Ok(serde_json::json!({ "name": name, "binding": binding(*handle), "size": layout[module.global_variables[*handle].ty].size, "fields": members }))
                }).collect::<Result<_>>()?;
                mapping.sort_by_key(|value| value["name"].as_str().unwrap_or_default().to_string());
                uniforms
                    .sort_by_key(|value| value["name"].as_str().unwrap_or_default().to_string());
                files.put(
                    "webgl2-bindings.json",
                    serde_json::to_vec_pretty(
                        &serde_json::json!({"samplers": mapping, "uniforms": uniforms}),
                    )?,
                );
                ("fragment.glsl", text.into_bytes())
            }
            "metal-fragment" => {
                let mut bindings = naga::back::msl::EntryPointResources::default();
                for (_, global) in module.global_variables.iter() {
                    if let Some(binding) = &global.binding {
                        let mut target = naga::back::msl::BindTarget::default();
                        match (binding.group, binding.binding) {
                            (0, 0) => target.texture = Some(0),
                            (0, 1) => {
                                target.sampler =
                                    Some(naga::back::msl::BindSamplerTarget::Resource(0))
                            }
                            (0, 2) => target.buffer = Some(0),
                            (1, 0) => target.buffer = Some(1),
                            _ => return Err("Unexpected Metal binding".into()),
                        }
                        bindings.resources.insert(binding.clone(), target);
                    }
                }
                let mut options = naga::back::msl::Options {
                    fake_missing_bindings: false,
                    lang_version: (2, 0),
                    ..Default::default()
                };
                options
                    .per_entry_point_map
                    .insert(ep.name.clone(), bindings);
                let (text, translation) =
                    naga::back::msl::write_string(module, info, &options, &Default::default())
                        .map_err(|e| backend(&e))?;
                backend_entry = translation
                    .entry_point_names
                    .into_iter()
                    .nth(reflection.entry)
                    .ok_or("Missing translated Metal entry")?
                    .map_err(|e| format!("Metal entry point: {e:?}"))?;
                ("fragment.metal", text.into_bytes())
            }
            _ => return Err(format!("Unsupported required backend: {profile}").into()),
        };
        let digest = hash(&bytes);
        files.put(filename, bytes);
        variants.push(
            serde_json::json!({"profile": profile, "file": filename, "sha256": digest, "entryPoint": backend_entry}),
        );
    }
    Ok(variants)
}

/// `<AssetId>Parameters` and `Effects.<AssetId>`, with every variant embedded.
pub fn csharp(
    definition: &Definition,
    reflection: &Reflection,
    variants: &[serde_json::Value],
    files: &Files,
) -> Result<String> {
    let uniform_size = reflection.uniform_size;
    // Every property reads and writes the uniform bytes in place. One method that
    // wrote all of them grew with the uniform's arrays: Mono took half a minute to
    // compile it for a 3,800 scalar table, on the UI thread of an Android app.
    let mut generated = format!(
        "// <auto-generated/>\nnamespace Doroti.Generated;\npublic sealed class {}Parameters {{\n private readonly byte[] _data = new byte[{uniform_size}];\n",
        definition.asset_id
    );
    for field in &reflection.uniform_fields {
        let (ty, accessor) = match field.scalar.as_str() {
            "f32" => ("float", "SingleLittleEndian"),
            "i32" => ("int", "Int32LittleEndian"),
            _ => ("uint", "UInt32LittleEndian"),
        };
        let primitives = "global::System.Buffers.Binary.BinaryPrimitives";
        let span = format!(
            "global::System.MemoryExtensions.AsSpan(_data, {})",
            field.offset
        );
        generated += &format!(
            " public {ty} {} {{ get => {primitives}.Read{accessor}({span}); init => {primitives}.Write{accessor}({span}, value); }}\n",
            field.name
        );
    }
    generated += " public global::Doroti.Ui.GpuEffectParameters Snapshot() => new(_data);\n}\n";
    let literal = |bytes: &[u8]| {
        bytes
            .iter()
            .map(|b| b.to_string())
            .collect::<Vec<_>>()
            .join(",")
    };
    generated += &format!(
        "public static partial class Effects {{ public static global::Doroti.Ui.GpuEffectProgram @{} {{ get; }} = new(\"{}\", {uniform_size}",
        definition.asset_id, definition.asset_id
    );
    // Programs without input options keep the original constructor and content hash.
    if definition.input_filter != "nearest" || definition.input_mip_levels != 1 {
        generated += &format!(
            ", global::Doroti.Ui.GpuEffectInputFilter.{}, {}",
            if definition.input_filter == "linear" {
                "Linear"
            } else {
                "Nearest"
            },
            definition.input_mip_levels
        );
    }
    for variant in variants {
        let profile = variant["profile"]
            .as_str()
            .ok_or("Missing variant profile")?;
        let ext = match profile {
            "vulkan-fragment" => "spv",
            "webgpu-fragment" => "wgsl",
            "webgl2-fragment" => "glsl",
            _ => "metal",
        };
        let fragment = files.get(&format!("fragment.{ext}"))?;
        let vertex = files.get(&format!("vertex.{ext}"))?;
        let binding_metadata = if ext == "glsl" {
            String::from_utf8(files.get("webgl2-bindings.json")?.to_vec())?
        } else {
            "{}".into()
        };
        let metadata_literal = serde_json::to_string(&binding_metadata)?;
        generated += &format!(
            ", new global::Doroti.Ui.GpuEffectVariant(\"{profile}\", \"{}\", new byte[]{{{}}}, new byte[]{{{}}}, {metadata_literal})",
            variant["entryPoint"]
                .as_str()
                .ok_or("Missing variant entry")?,
            literal(vertex),
            literal(fragment)
        );
    }
    generated += "); }\n";
    Ok(generated)
}
