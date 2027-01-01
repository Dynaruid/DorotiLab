// Port of Flutter's packages/flutter/lib/src/material/shaders/ink_sparkle.frag.
// Copyright 2014 The Flutter Authors. BSD-style license.

struct Params {
    u_color: vec4f,
    u_composite_1: vec4f,
    u_center: vec2f,
    u_max_radius: f32,
    u_resolution_scale: vec2f,
    u_noise_scale: vec2f,
    u_noise_phase: f32,
    u_circle1: vec2f,
    u_circle2: vec2f,
    u_circle3: vec2f,
    u_rotation1: vec2f,
    u_rotation2: vec2f,
    u_rotation3: vec2f,
}
@group(1) @binding(0) var<uniform> params: Params;

const PI: f32 = 3.1415926535897932384626;
const TURBULENCE_SCALE: vec2f = vec2f(0.8);

// GLSL mod, not WGSL %: the result follows the sign of y, so negative
// coordinates keep tiling in the same direction.
fn mod_scalar(x: vec2f, y: f32) -> vec2f {
    return x - y * floor(x / y);
}

fn mod_vector(x: vec2f, y: vec2f) -> vec2f {
    return x - y * floor(x / y);
}

fn triangle_noise(point: vec2f) -> f32 {
    var n = fract(point * vec2f(5.3987, 5.4421));
    n += dot(n.yx, n.xy + vec2f(21.5351, 14.3137));
    let xy = n.x * n.y;
    return fract(xy * 95.4307) + fract(xy * 75.04961) - 1.0;
}

fn threshold(v: f32, l: f32, h: f32) -> f32 {
    return step(l, v) * (1.0 - step(h, v));
}

fn rotate2d(rotation: vec2f, value: vec2f) -> vec2f {
    return vec2f(
        rotation.x * value.x + rotation.y * value.y,
        -rotation.y * value.x + rotation.x * value.y);
}

fn soft_circle(uv: vec2f, xy: vec2f, radius: f32, blur: f32) -> f32 {
    let blur_half = blur * 0.5;
    let d = distance(uv, xy);
    return 1.0 - smoothstep(1.0 - blur_half, 1.0 + blur_half, d / radius);
}

fn soft_ring(uv: vec2f, xy: vec2f, radius: f32, thickness: f32, blur: f32) -> f32 {
    let circle_outer = soft_circle(uv, xy, radius + thickness, blur);
    let circle_inner = soft_circle(uv, xy, max(radius - thickness, 0.0), blur);
    return clamp(circle_outer - circle_inner, 0.0, 1.0);
}

fn circle_grid(resolution: vec2f, point: vec2f, xy: vec2f, rotation: vec2f, cell_diameter: f32) -> f32 {
    var p = rotate2d(rotation, xy - point) + xy;
    p = mod_scalar(p, cell_diameter) / resolution;
    let cell_uv = cell_diameter / resolution.y * 0.5;
    let r = 0.65 * cell_uv;
    return soft_circle(p, vec2f(cell_uv), r, r * 50.0);
}

fn sparkle_value(uv: vec2f, t: f32) -> f32 {
    let n = triangle_noise(uv);
    var s = threshold(n, 0.0, 0.05);
    s += threshold(n + sin(PI * (t + 0.35)), 0.1, 0.15);
    s += threshold(n + sin(PI * (t + 0.7)), 0.2, 0.25);
    s += threshold(n + sin(PI * (t + 1.05)), 0.3, 0.35);
    return clamp(s, 0.0, 1.0) * 0.55;
}

fn turbulence_value(uv: vec2f) -> f32 {
    let uv_scale = uv * TURBULENCE_SCALE;
    let g1 = circle_grid(TURBULENCE_SCALE, uv_scale, params.u_circle1, params.u_rotation1, 0.17);
    let g2 = circle_grid(TURBULENCE_SCALE, uv_scale, params.u_circle2, params.u_rotation2, 0.2);
    let g3 = circle_grid(TURBULENCE_SCALE, uv_scale, params.u_circle3, params.u_rotation3, 0.275);
    let v = (g1 * g1 + g2 - g3) * 0.5;
    return clamp(0.45 + 0.8 * v, 0.0, 1.0);
}

fn ink_sparkle(frag_coord: vec2f) -> vec4f {
    let u_alpha = params.u_composite_1.x;
    let u_sparkle_alpha = params.u_composite_1.y;
    let u_blur = params.u_composite_1.z;
    let u_radius_scale = params.u_composite_1.w;
    let uv = frag_coord * params.u_resolution_scale;
    let density_uv = uv - mod_vector(frag_coord, params.u_noise_scale);
    let radius = params.u_max_radius * u_radius_scale;
    let turbulence = turbulence_value(uv);
    let ring = soft_ring(frag_coord, params.u_center, radius, 0.05 * params.u_max_radius, u_blur);
    let sparkle = sparkle_value(density_uv, params.u_noise_phase) * ring * turbulence * u_sparkle_alpha;
    let wave_alpha = soft_circle(frag_coord, params.u_center, radius, u_blur) * u_alpha * params.u_color.a;
    let wave_color = vec4f(params.u_color.rgb * wave_alpha, wave_alpha);
    return mix(wave_color, vec4f(1.0), sparkle);
}
