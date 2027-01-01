// Interpolating calibrated variances is a Gaussian approximation, not an exact Gaussian.
struct Params {
    size: vec2f,
    ramp: vec3f,
    sigmas: vec2f,
    interval: vec2f,
    lowerRatio: vec2f,
    upperRatio: vec2f,
    lastInterval: f32,
    firstInterval: f32,
    lowerOffset: vec2f,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var inputImage: texture_2d<f32>;
@group(0) @binding(1) var inputSampler: sampler;
@group(0) @binding(3) var upperImage: texture_2d<f32>;

// Skia binds each stage as a shader and samples it at the local point itself.
fn sample_lower(point: vec2f) -> vec4f {
    return textureSampleLevel(inputImage, inputSampler, point / vec2f(textureDimensions(inputImage)), 0.0);
}

fn sample_upper(point: vec2f) -> vec4f {
    return textureSampleLevel(upperImage, inputSampler, point / vec2f(textureDimensions(upperImage)), 0.0);
}

fn blend_stage(p: vec2f) -> vec4f {
    let sigma = ramp_sigma(params.ramp, params.sigmas, p);
    // Half-open bands prevent duplicate premultiplied coverage at boundaries.
    if ((params.firstInterval < 0.5 && sigma < params.interval.x)
        || (params.lastInterval < 0.5 && sigma >= params.interval.y)) { return vec4f(0.0); }
    // The cropped lower stage keeps its own origin; the upper stage does not move.
    let lower = sample_lower(p * params.lowerRatio + params.lowerOffset);
    let variance = sigma * sigma;
    let lo = params.interval.x * params.interval.x;
    let hi = params.interval.y * params.interval.y;
    let weight = clamp((variance - lo) / (hi - lo), 0.0, 1.0);
    return mix(lower, sample_upper(p * params.upperRatio), weight);
}
