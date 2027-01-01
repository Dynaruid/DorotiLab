struct Params {
    size: vec2f,
    lowerScale: vec2f,
    upperScale: vec2f,
    split: f32,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var lower: texture_2d<f32>;
@group(0) @binding(1) var shared_sampler: sampler;
@group(0) @binding(3) var upper: texture_2d<f32>;

fn sample_lower(point: vec2f) -> vec4f {
    return textureSampleLevel(lower, shared_sampler, point / vec2f(textureDimensions(lower)), 0.0);
}

fn sample_upper(point: vec2f) -> vec4f {
    return textureSampleLevel(upper, shared_sampler, point / vec2f(textureDimensions(upper)), 0.0);
}

// Left of the split shows the lower child, right of it the upper one.
fn two_children(point: vec2f) -> vec4f {
    let a = sample_lower(point * params.lowerScale);
    let b = sample_upper(point * params.upperScale);
    if (point.x < params.split) { return a; }
    return b;
}
