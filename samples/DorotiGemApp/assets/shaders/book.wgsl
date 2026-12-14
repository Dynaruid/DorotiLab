@group(0) @binding(0) var pages: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;

// The two open pages are drawn flat, then laid over the arch of the book.
// Each page climbs from its outer edge towards the spine and rolls into the fold.
struct Spread {
    frame: vec4f,   // screen origin and size of the effect
    book: vec4f,    // flat width and height, leaf length, texels per page unit
    form: vec4f,    // swell, depth of the fold, its width over the leaf, pages run along x
    lamp: vec4f,    // unit vector towards the lamp, pixel ratio
    low0: vec4f,    // screen to book on the plane of the resting fore-edge; w: steps down the view ray
    low1: vec4f,
    low2: vec4f,
    high0: vec4f,   // and one unit above it
    high1: vec4f,
    high2: vec4f,
}
@group(1) @binding(0) var<uniform> b: Spread;

// Height of the paper and its slope, by distance from the spine in leaf lengths.
fn lift(d: f32) -> vec2f {
    let e = exp(-d/b.form.z);
    return vec2f(b.form.x*(1.0 - d)*(1.0 - e) + b.form.y*e,
        -b.form.x*(1.0 - e) + (b.form.x*(1.0 - d) - b.form.y)*e/b.form.z);
}

fn plane(r0: vec4f, r1: vec4f, r2: vec4f, p: vec2f) -> vec2f {
    let v = vec3f(p, 1.0);
    return vec2f(dot(r0.xyz, v), dot(r1.xyz, v)) / dot(r2.xyz, v);
}

@fragment fn fs_main(@location(0) uv: vec2f) -> @location(0) vec4f {
    let p = b.frame.xy + uv*b.frame.zw;
    let low = plane(b.low0, b.low1, b.low2, p);
    let climb = plane(b.high0, b.high1, b.high2, p) - low;
    let wide = b.form.w > 0.5;
    let leaf = b.book.z;
    // Walk the view ray down to the paper.
    var z = 0.0;
    let steps = i32(b.low0.w);
    for (var i = 0; i < steps; i++) {
        let at = low + climb*z;
        z = lift(min(1.0, abs(select(at.y, at.x, wide) - leaf)/leaf)).x;
    }
    let at = low + climb*z;
    let margin = min(min(at.x, b.book.x - at.x), min(at.y, b.book.y - at.y));
    let cover = clamp(margin*b.lamp.w + 0.5, 0.0, 1.0);
    if (cover <= 0.0) { return vec4f(0.0); }

    let ink = textureSampleLevel(pages, linearSampler, at*b.book.w/b.frame.zw, 0.0);
    var color = ink.rgb + vec3f(0.961, 0.933, 0.875)*(1.0 - ink.a);
    let along = select(at.y, at.x, wide) - leaf;
    let d = min(1.0, abs(along)/leaf);
    let slope = sign(along)*lift(d).y/leaf;
    let normal = normalize(select(vec3f(0.0, -slope, 1.0), vec3f(-slope, 0.0, 1.0), wide));
    let lit = clamp(dot(normal, b.lamp.xyz)/b.lamp.z, 0.0, 1.35);
    // The fold sees little of the room; the lamp thins out across the spread.
    let closed = (1.0 - 0.38*exp(-d/(b.form.z*1.5))) * (1.0 - 0.07*exp(-d/0.32));
    let away = dot((at - b.book.xy*0.5)/b.book.x, normalize(-b.lamp.xy));
    let seam = 1.0 - 0.5*(1.0 - smoothstep(0.0, 1.6, abs(along)));
    let edge = 1.0 - 0.05*(1.0 - smoothstep(0.0, 0.035, 1.0 - d));
    let tone = (0.37 + 0.62*lit) * closed * (1.0 - 0.07*away) * seam * edge;
    // Shade falls a little warm, as lamplight does on ivory stock.
    color *= tone * mix(vec3f(0.86, 0.78, 0.70), vec3f(1.0), clamp(tone, 0.0, 1.0));
    let noise = fract(52.982 * fract(dot(floor(p*b.lamp.w), vec2f(0.06711, 0.00584)))) - 0.5;
    return vec4f((color + noise/255.0)*cover, cover);
}
