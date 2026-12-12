// The CPU buffer consists entirely of 16-byte rows, including four temperatures per row.
struct Ice {
    view: vec4f,    // logical width, height, thickness, frost
    light: vec4f,   // pointer xy, specular strength, dispersion
    quality: vec4f, // sample count, visible impacts, detailed lighting, reserved
    grid: vec4f,    // origin xy, spacing xy
    impacts: array<vec4f, 8>,
    melt: array<vec4f, 240>,
}
@group(0) @binding(0) var page: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;
@group(1) @binding(0) var<uniform> ice: Ice;

fn hash(p: vec2f) -> f32 {
    var q = fract(p.xyx * vec3f(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

fn noise(p: vec2f) -> f32 {
    let i = floor(p);
    let f = fract(p);
    let a = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2f(1, 0)), a.x),
               mix(hash(i + vec2f(0, 1)), hash(i + 1.0), a.x), a.y);
}

fn temperature(i: vec2u) -> f32 {
    let n = i.y * 40u + i.x;
    return ice.melt[n / 4u][n % 4u];
}

fn thaw(p: vec2f) -> f32 {
    let pos = clamp((p - ice.grid.xy) / ice.grid.zw, vec2f(0), vec2f(39, 23));
    let i = min(vec2u(pos), vec2u(38, 22));
    let a = pos - vec2f(i);
    return mix(mix(temperature(i), temperature(i + vec2u(1, 0)), a.x),
               mix(temperature(i + vec2u(0, 1)), temperature(i + 1u), a.x), a.y);
}

// A crystal fan has a stem and pairs of progressively shorter branches.
// Evaluate in the local coordinates of a single jittered frost cell.
fn rime(p: vec2f, scale: f32, warp: f32) -> f32 {
    let q = p / scale + vec2f(0.19 * sin(p.y / 51.0), 0.25 * sin(p.x / 63.0));
    let cell = floor(q);
    let axis = hash(cell) * 6.283185;
    let direction = vec2f(cos(axis), sin(axis));
    let v = (fract(q) - 0.5) * scale;
    let u = vec2f(dot(v, direction), dot(v, vec2f(-direction.y, direction.x)));
    let across = abs(u.x + warp * 2.5);
    let along = u.y + 0.38 * scale;
    let taper = clamp(0.36 * scale - abs(u.y) * 0.79, 0.0, scale);
    let branch = abs(fract((along - across * 0.78) / 4.2) - 0.5) * 4.2;
    let needles = 1.0 - smoothstep(0.0, 0.95, min(across, branch));
    return needles * (1.0 - smoothstep(0.0, taper + 0.01, across)) * (1.0 - smoothstep(0.24, 0.48, length(v) / scale));
}

fn bubble(p: vec2f) -> f32 {
    let q = p / 34.0;
    let seed = hash(floor(q));
    let d = (fract(q) - 0.2 - 0.6 * vec2f(seed, hash(floor(q) + 9.0))) * 34.0;
    let radius = 0.8 + seed * seed * 2.9;
    let ring = 1.0 - smoothstep(0.0, 0.72, abs(length(d) - radius));
    let glint = 1.0 - smoothstep(0.0, 0.8, length(d + radius * 0.48));
    return (ring * (0.22 - 0.19 * d.y / radius) + glint * 0.9) * smoothstep(0.48, 0.96, seed);
}

// Evaluate the two nearest cell centres only inside a growing impact.
fn fracture(p: vec2f, warp: f32) -> f32 {
    var line = 0.0;
    for (var k = 0; k < i32(ice.quality.y); k++) {
        let hit = ice.impacts[k];
        let d = distance(p, hit.xy);
        if (d < hit.z) {
            let q = (p - hit.xy) / 29.0 + warp * 0.095 + hit.w;
            var nearest = vec2f(10);
            for (var y = -1; y <= 1; y++) {
                for (var x = -1; x <= 1; x++) {
                    let v = vec2f(f32(x), f32(y));
                    let cell = floor(q) + v;
                    let delta = v + 0.15 + 0.7 * vec2f(hash(cell), hash(cell + 27.6)) - fract(q);
                    let r = dot(delta, delta);
                    nearest = vec2f(min(r, nearest.x), min(max(r, nearest.x), nearest.y));
                }
            }
            let edge = 1.0 - smoothstep(0.0, 0.055, nearest.y - nearest.x);
            // Split a few long spokes from the impact, with a small kink at each cell.
            let arm = (p - hit.xy) + vec2f(warp * 2.0, warp * -1.6);
            let angle = atan2(arm.y, arm.x + 0.001) + hit.w * 0.71;
            let rays = abs(sin(3.5 * angle + sin(angle * 5.0) * 0.42)) * d;
            let split = 1.0 - smoothstep(0.2, 3.8, rays);
            line = max(line, max(split, edge * 0.58) * (1.0 - smoothstep(hit.z * 0.56, hit.z, d)));
        }
    }
    return line;
}

fn samplePage(uv: vec2f, halfPixel: vec2f) -> vec4f {
    return textureSampleLevel(page, linearSampler, clamp(uv, halfPixel, 1.0 - halfPixel), 0.0);
}

@fragment fn fs_main(@location(0) uv: vec2f) -> @location(0) vec4f {
    let halfPixel = 0.5 / vec2f(textureDimensions(page));
    let original = samplePage(uv, halfPixel);
    let size = ice.view.xy;
    let p = uv * size;
    let drift = noise(p / 86.0);
    let ripple = noise(p / 24.0 + drift);
    let facets = abs(noise(p / 11.0 + ripple) - 0.5);
    let grain = hash(floor(p * 1.6));
    let cracks = fracture(p, facets);
    let border = min(p, size - p);
    let rimWidth = min(min(size.x, size.y) * 0.33, 146.0);
    // A thinner band across the middle of each horizontal edge keeps the controls readable.
    let lip = smoothstep(0.08, 0.33, border.x / size.x);
    let depth = min(border.x, border.y * (1.0 + 0.72 * lip)) - 0.32 * max(0.0, rimWidth - max(border.x, border.y));
    let veins = noise(p / 6.5 + drift * 4.0);
    let rim = 1.0 - smoothstep(-0.36, 1.0, depth / rimWidth + 0.92 * (ripple - 0.5) + 0.27 * (veins - 0.5));
    let cloud = rim * rim;
    let crystal = rime(p + 17.0, 57.0, veins) + 0.56 * rime(p.yx + 43.0, 32.0, drift);
    let water = smoothstep(0.11, 0.76, thaw(p) + (veins - 0.5) * 0.16);
    let amount = ice.view.z * (1.0 - water);
    let h = (4.0 * drift + 0.72 * ripple + 0.19 * facets) * (0.68 + 0.42 * rim) + 0.11 * rim * veins - cracks * 0.6 - water * 2.0;
    let slope = vec2f(dpdx(h), dpdy(h)) / max(fwidth(p), vec2f(0.001));
    let normal = normalize(vec3f(-slope * (1.4 + 1.3 * amount), 1.0));
    let delta = normal.xy * amount * 17.0 / size;
    let t = uv + delta;
    let frost = min(1.0, amount * ice.view.w * (0.12 + 0.25 * ripple + 2.2 * cloud));
    var color = samplePage(t, halfPixel);
    if (ice.light.w > 0.0) {
        color.r = samplePage(t + delta * 0.15, halfPixel).r;
        color.b = samplePage(t - delta * 0.15, halfPixel).b;
    }
    let radius = (0.8 + 6.0 * frost) / size;
    if (ice.quality.x >= 5.0) {
        let x = vec2f(radius.x, 0);
        let y = vec2f(0, radius.y);
        var blur = samplePage(t + x, halfPixel) + samplePage(t - x, halfPixel)
                 + samplePage(t + y, halfPixel) + samplePage(t - y, halfPixel);
        if (ice.quality.x >= 9.0) {
            blur += samplePage(t + radius, halfPixel) + samplePage(t - radius, halfPixel)
                  + samplePage(t + x - y, halfPixel) + samplePage(t - x + y, halfPixel);
        }
        color = mix(color, (color + blur) / ice.quality.x, min(1.0, frost * 1.7));
    }
    let light = normalize(vec3f(ice.light.xy - p, 280.0));
    let shine = max(dot(normal, normalize(light + vec3f(0, 0, 1))), 0.0);
    var specular = 0.09 * shine * shine;
    if (ice.quality.z > 0.0) {
        specular = 0.24 * pow(shine, 38.0) + 0.35 * pow(1.0 - normal.z, 2.0);
    }
    let film = water * (1.0 - water) * (0.64 + 0.78 * shine);
    let shift = clamp((ice.light.xy - p) * 0.013, vec2f(-6), vec2f(6));
    let air = bubble(p + shift + delta * size) * (0.48 + rim);
    let needles = rim * crystal * ice.view.w * 1.25;
    let tint = vec3f(0.73, 0.91, 1.0);
    let base = color.rgb / max(color.a, 0.0001);
    let frozen = mix(base, tint, clamp(frost * (0.57 + grain * 0.37) + amount * 0.024, 0.0, 1.0));
    let lit = frozen + tint * (amount * (specular * ice.light.z * 0.68 + cracks * 1.35 + air + needles) + film * ice.view.z);
    return vec4f(clamp(lit, vec3f(0), vec3f(1)) * original.a, original.a);
}
