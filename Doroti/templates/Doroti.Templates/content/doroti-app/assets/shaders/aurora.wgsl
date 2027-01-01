// A Skia paint written in WGSL. The build generates the SkSL and the C# binding
// (Doroti.Generated.AuroraShader) from this file and aurora.effect.json.
struct Params {
    uSize: vec2f,
    uPhase: f32,
}
@group(1) @binding(0) var<uniform> params: Params;

fn aurora(position: vec2f) -> vec4f {
    let uv = position / max(params.uSize, vec2f(1.0));
    return vec4f(uv.x, 0.35 + 0.35 * sin(params.uPhase + uv.x * 6.2831853), uv.y, 1.0);
}
