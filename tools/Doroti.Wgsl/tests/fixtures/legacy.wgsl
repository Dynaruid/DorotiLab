struct Frame { size: vec2<u32>, source: vec2<u32>, scale: vec2<f32>, time: f32, pixel_ratio: f32 }
struct Params { tint: vec3<f32>, gain: f32, offsets: array<vec4<f32>, 3>, transform: mat2x2<f32>, mode: u32, bias: i32 }
@group(0) @binding(0) var input_texture: texture_2d<f32>;
@group(0) @binding(1) var input_sampler: sampler;
@group(0) @binding(2) var<uniform> frame: Frame;
@group(1) @binding(0) var<uniform> params: Params;

@fragment fn fs_main(@location(0) uv: vec2<f32>) -> @location(0) vec4<f32> {
    var color = textureSampleLevel(input_texture, input_sampler, params.transform * uv + params.offsets[1].xy, 0.0);
    if (params.mode == 1u) { color = vec4<f32>(color.rgb * params.tint, color.a); }
    return color * params.gain + vec4<f32>(f32(params.bias) * frame.time);
}
