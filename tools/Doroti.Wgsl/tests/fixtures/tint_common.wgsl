// Shared by the fixtures: premultiplied tint.
fn tinted(color: vec4f, tint: vec3f, gain: f32) -> vec4f {
    return vec4f(color.rgb * tint, color.a) * gain;
}
