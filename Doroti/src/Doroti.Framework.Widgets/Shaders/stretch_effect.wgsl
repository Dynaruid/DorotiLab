// Port of Flutter's packages/flutter/lib/src/widgets/shaders/stretch_effect.frag.
// Copyright 2014 The Flutter Authors. BSD-style license.

struct Params {
    u_size: vec2f,
    u_max_stretch_intensity: f32,
    u_overscroll_x: f32,
    u_overscroll_y: f32,
    u_interpolation_strength: f32,
}
@group(1) @binding(0) var<uniform> params: Params;
@group(0) @binding(0) var u_texture: texture_2d<f32>;
@group(0) @binding(1) var u_sampler: sampler;

// Skia binds the filtered child as a shader and samples it at the local point itself.
fn sample_texture(point: vec2f) -> vec4f {
    return textureSampleLevel(u_texture, u_sampler, point / vec2f(textureDimensions(u_texture)), 0.0);
}

fn ease_in(t: f32, d: f32) -> f32 {
    return t * d;
}

fn compute_overscroll_start(
    in_pos: f32, overscroll: f32, stretch_affected_dist: f32,
    inverse_stretch_affected_dist: f32, distance_stretched: f32,
    interpolation_strength: f32) -> f32 {
    let offset_pos = stretch_affected_dist - in_pos;
    let pos_based_variation = mix(
        1.0, ease_in(offset_pos, inverse_stretch_affected_dist), interpolation_strength);
    let stretch_intensity = overscroll * pos_based_variation;
    return distance_stretched - (offset_pos / (1.0 + stretch_intensity));
}

fn compute_overscroll_end(
    in_pos: f32, overscroll: f32, reverse_stretch_dist: f32,
    stretch_affected_dist: f32, inverse_stretch_affected_dist: f32,
    distance_stretched: f32, interpolation_strength: f32,
    viewport_dimension: f32) -> f32 {
    let offset_pos = in_pos - reverse_stretch_dist;
    let pos_based_variation = mix(
        1.0, ease_in(offset_pos, inverse_stretch_affected_dist), interpolation_strength);
    let stretch_intensity = (-overscroll) * pos_based_variation;
    return viewport_dimension - (distance_stretched - (offset_pos / (1.0 + stretch_intensity)));
}

fn compute_stretched_effect(
    in_pos: f32, overscroll: f32, stretch_affected_dist: f32,
    inverse_stretch_affected_dist: f32, distance_stretched: f32,
    distance_diff: f32, interpolation_strength: f32, viewport_dimension: f32) -> f32 {
    if (overscroll > 0.0) {
        if (in_pos <= stretch_affected_dist) {
            return compute_overscroll_start(
                in_pos, overscroll, stretch_affected_dist, inverse_stretch_affected_dist,
                distance_stretched, interpolation_strength);
        }
        return distance_diff + in_pos;
    }
    if (overscroll < 0.0) {
        let affected_start = viewport_dimension - stretch_affected_dist;
        if (in_pos >= affected_start) {
            return compute_overscroll_end(
                in_pos, overscroll, affected_start, stretch_affected_dist,
                inverse_stretch_affected_dist, distance_stretched,
                interpolation_strength, viewport_dimension);
        }
        return -distance_diff + in_pos;
    }
    return in_pos;
}

fn stretch_effect(position: vec2f) -> vec4f {
    let uv = position / max(params.u_size, vec2f(1.0));
    let is_vertical = params.u_overscroll_y != 0.0;
    var overscroll = params.u_overscroll_x;
    if (is_vertical) { overscroll = params.u_overscroll_y; }
    overscroll *= params.u_max_stretch_intensity;
    let distance_stretched = 1.0 / (1.0 + abs(overscroll));
    let distance_diff = distance_stretched - 1.0;
    var out_u = uv.x;
    var out_v = uv.y;
    if (is_vertical) {
        out_v = compute_stretched_effect(
            uv.y, overscroll, 1.0, 1.0, distance_stretched, distance_diff,
            params.u_interpolation_strength, 1.0);
    } else {
        out_u = compute_stretched_effect(
            uv.x, overscroll, 1.0, 1.0, distance_stretched, distance_diff,
            params.u_interpolation_strength, 1.0);
    }
    return sample_texture(vec2f(out_u * params.u_size.x, out_v * params.u_size.y));
}
