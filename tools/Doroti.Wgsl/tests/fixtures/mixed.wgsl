// One kernel for the standalone GPU pass and for Skia.
struct Frame { size: vec2<u32>, source: vec2<u32>, scale: vec2<f32>, time: f32, pixel_ratio: f32 }
struct Params {
    size: vec2f,
    tint: vec3f,
    gain: f32,
}
@group(0) @binding(0) var input_texture: texture_2d<f32>;
@group(0) @binding(1) var input_sampler: sampler;
@group(0) @binding(2) var<uniform> frame: Frame;
@group(1) @binding(0) var<uniform> params: Params;

fn sample_input(point: vec2f) -> vec4f {
    return textureSampleLevel(input_texture, input_sampler, point / vec2f(frame.size), 0.0);
}

fn mixed_kernel(point: vec2f) -> vec4f {
    var sum = vec4f(0.0);
    for (var i = -1; i <= 1; i++) {
        sum += sample_input(point + vec2f(f32(i), 0.0));
    }
    return tinted(sum * (1.0 / 3.0), params.tint, params.gain);
}

@fragment fn fs_main(@location(0) uv: vec2<f32>) -> @location(0) vec4<f32> {
    return mixed_kernel(uv * vec2f(frame.size));
}
