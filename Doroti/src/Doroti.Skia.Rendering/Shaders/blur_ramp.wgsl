// Shared by the variable blur passes: sigma along the ramp, in working pixels.
fn ramp_sigma(ramp: vec3f, sigmas: vec2f, point: vec2f) -> f32 {
    let t = clamp(dot(ramp.xy, point) + ramp.z, 0.0, 1.0);
    return mix(sigmas.x, sigmas.y, t);
}
