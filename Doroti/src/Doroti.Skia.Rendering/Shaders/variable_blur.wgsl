// Doroti-original variable Gaussian pass. One source serves Gaussian and Fast Gaussian.
struct Params {
    size: vec2f,
    ramp: vec3f,
    sigmas: vec2f,
    axis: vec2f,
    samples: f32,
    fastKernel: f32,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var inputImage: texture_2d<f32>;
@group(0) @binding(1) var inputSampler: sampler;

// Skia binds the input as a shader and samples it at the local point itself.
fn sample_input(point: vec2f) -> vec4f {
    return textureSampleLevel(inputImage, inputSampler, point / vec2f(textureDimensions(inputImage)), 0.0);
}

// Pair neighbouring Gaussian weights, keeping their spacing at one working
// pixel until the sample budget is exhausted. Dilating a fixed seven-read
// kernel leaves isolated copies of the input at large sigma (including its
// overly sharp centre). Recompute both weights and tap count for this sigma.
fn fast_gaussian(p: vec2f, sigma: f32, deviceScale: f32) -> vec4f {
    let deviceRadius = 3.0 * sigma * deviceScale;
    // Pairing sparse taps is not equivalent to pairing adjacent texels. Allow
    // twice the read budget before increasing spacing, including sigma 24 at
    // DPR 3 / quarter resolution. The loop remains bounded at 64 pairs.
    let budget = min(128.0, 4.0 * params.samples);
    let count = min(budget, floor(deviceRadius));
    let stepSize = max(1.0, deviceRadius / budget) / deviceScale;
    let zStep = stepSize / sigma;
    var ratio = exp(-0.5 * zStep * zStep);
    let ratioStep = ratio * ratio;
    var weight = 1.0;
    var weightSum = 1.0;
    var sum = sample_input(p);
    for (var i = 0; i < 64; i++) {
        let tap = 2.0 * f32(i) + 1.0;
        if (tap > count) { break; }
        weight *= ratio;
        ratio *= ratioStep;
        let first = weight;
        var second = 0.0;
        if (tap + 1.0 <= count) {
            weight *= ratio;
            ratio *= ratioStep;
            second = weight;
        }
        let paired = first + second;
        let offset = params.axis * (stepSize * (tap + second / paired));
        sum += paired * (sample_input(p + offset) + sample_input(p - offset));
        weightSum += 2.0 * paired;
    }
    return sum / weightSum;
}

fn variable_blur(p: vec2f) -> vec4f {
    let sigma = ramp_sigma(params.ramp, params.sigmas, p);
    if (sigma <= 0.0001) { return sample_input(p); }
    let deviceScale = length(params.axis);
    let deviceSigma = sigma * deviceScale;
    var fast = vec4f(0.0);
    let useFast = params.fastKernel > 0.5 && params.samples >= 3.0 && deviceSigma > 2.0;
    if (useFast) {
        fast = fast_gaussian(p, sigma, deviceScale);
        if (deviceSigma >= 3.0) { return fast; }
    }
    let radius = 3.0 * sigma;
    let count = min(params.samples, max(1.0, ceil(radius * deviceScale)));
    let stepSize = radius / count;
    var sum = sample_input(p);
    var weightSum = 1.0;
    // Gaussian recurrence: one exponential per pixel instead of one per tap.
    let zStep = 3.0 / count;
    var ratio = exp(-0.5 * zStep * zStep);
    let ratioStep = ratio * ratio;
    var weight = 1.0;
    for (var i = 1; i <= 64; i++) {
        if (f32(i) > count) { break; }
        let d = f32(i) * stepSize;
        weight *= ratio;
        ratio *= ratioStep;
        let offset = params.axis * d;
        sum += weight * (sample_input(p + offset) + sample_input(p - offset));
        weightSum += 2.0 * weight;
    }
    let exact = sum / weightSum;
    // Avoid a visible kernel switch near the sharp end.
    if (useFast) { return mix(exact, fast, deviceSigma - 2.0); }
    return exact;
}
