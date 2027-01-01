// vec3f is aligned to 16 bytes in WGSL and takes 12: padding before and after it.
struct Params {
    size: vec2f,
    tint: vec3f,
    shift: vec2f,
    gain: f32,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var source_sampler: sampler;

fn sample_source(point: vec2f) -> vec4f {
    return textureSampleLevel(source, source_sampler, point / vec2f(textureDimensions(source)), 0.0);
}

fn padded_filter(point: vec2f) -> vec4f {
    return tinted(sample_source(point + params.shift), params.tint, params.gain);
}
