// Doroti-original Dual Kawase kernels. Pixel coordinates use actual image ratios.
struct Params {
    size: vec2f,
    ratio: vec2f,
    upsample: f32,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var inputImage: texture_2d<f32>;
@group(0) @binding(1) var inputSampler: sampler;

// Skia binds the input as a shader and samples it at the local point itself.
fn sample_input(point: vec2f) -> vec4f {
    return textureSampleLevel(inputImage, inputSampler, point / vec2f(textureDimensions(inputImage)), 0.0);
}

fn kawase_blur(p: vec2f) -> vec4f {
    let q = p * params.ratio;
    if (params.upsample < 0.5) {
        var c = 4.0 * sample_input(q);
        c += sample_input(q + vec2f(-1.0, -1.0));
        c += sample_input(q + vec2f(1.0, -1.0));
        c += sample_input(q + vec2f(-1.0, 1.0));
        c += sample_input(q + vec2f(1.0, 1.0));
        return c * 0.125;
    }
    var c = sample_input(q + vec2f(-1.0, 0.0));
    c += sample_input(q + vec2f(1.0, 0.0));
    c += sample_input(q + vec2f(0.0, -1.0));
    c += sample_input(q + vec2f(0.0, 1.0));
    c += 2.0 * sample_input(q + vec2f(-0.5, -0.5));
    c += 2.0 * sample_input(q + vec2f(0.5, -0.5));
    c += 2.0 * sample_input(q + vec2f(-0.5, 0.5));
    c += 2.0 * sample_input(q + vec2f(0.5, 0.5));
    // Skia multiplies by the reciprocal of a constant divisor; written out, the
    // generated effect keeps the hand-written one's pixels.
    return c * (1.0 / 12.0);
}
