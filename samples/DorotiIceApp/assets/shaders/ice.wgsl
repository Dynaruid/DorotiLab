// Ice: the window pane in front of the finished scene. Everything is in window space, so
// wiped tracks, crystals and drops stay put while the first pass redraws the view behind them.
// The CPU buffer is 16-byte rows throughout: 8 header rows, 8 drops, then 4 wetness cells per row.
struct Ice {
    view: vec4f,    // logical width, height, thickness, frost
    eye: vec4f,     // view x, view y, focus on the wick, quality
    lantern: vec4f, // projected wick x, y, flame light, pane heat
    pane: vec4f,    // heat centre x, y at the centre view, lantern unit, visible drops
    stroke: vec4f,  // fingertip x, y, travel direction x, y
    touch: vec4f,   // stroke strength, hold ring strength, hold ring radius, reserved
    grid: vec4f,    // origin x, y, spacing x, y
    spare: vec4f,
    drops: array<vec4f, 8>, // centre x, y, radius, age
    melt: array<vec4f, 960>,
}
@group(0) @binding(0) var page: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;
@group(1) @binding(0) var<uniform> ice: Ice;

const WARM = vec3f(1.0, 0.55, 0.16);
const COOL = vec3f(0.60, 0.74, 0.92);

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

fn decode(c: vec3f) -> vec3f { return pow(max(c, vec3f(0)), vec3f(2.2)); }
fn encode(c: vec3f) -> vec3f { return pow(clamp(c, vec3f(0), vec3f(1)), vec3f(1.0 / 2.2)); }

fn wetness(i: vec2u) -> f32 {
    let n = i.y * 80u + i.x;
    return ice.melt[n / 4u][n % 4u];
}

// Quadratic B-spline over the 3 x 3 nearest cells: the wet boundary comes out as a smooth
// curve instead of following the grid.
fn thaw(p: vec2f) -> f32 {
    let pos = clamp((p - ice.grid.xy) / ice.grid.zw, vec2f(0), vec2f(79, 47));
    let c = floor(pos + 0.5);
    let f = pos - c;
    let wx = vec3f(0.5 * (0.5 - f.x) * (0.5 - f.x), 0.75 - f.x * f.x, 0.5 * (0.5 + f.x) * (0.5 + f.x));
    let wy = vec3f(0.5 * (0.5 - f.y) * (0.5 - f.y), 0.75 - f.y * f.y, 0.5 * (0.5 + f.y) * (0.5 + f.y));
    var sum = 0.0;
    for (var j = 0; j < 3; j++) {
        for (var i = 0; i < 3; i++) {
            let cell = clamp(c + vec2f(f32(i) - 1.0, f32(j) - 1.0), vec2f(0), vec2f(79, 47));
            sum += wx[i] * wy[j] * wetness(vec2u(cell));
        }
    }
    return sum;
}

// How close a point is to the window frame: 1 at the frame, 0 from 42% of the short side inwards.
fn frame(p: vec2f) -> f32 {
    let border = min(p, ice.view.xy - p);
    return 1.0 - smoothstep(0.0, 0.42, min(border.x, border.y) / min(ice.view.x, ice.view.y));
}

// The pane is warmest in front of the flame. The patch belongs to the glass, not to the view.
fn warmthAt(p: vec2f) -> f32 {
    let away = distance(p, ice.pane.xy) / ice.pane.z;
    return ice.lantern.w * exp(-away * away / 3.4);
}

// A fern: a stem with paired barbs, rooted towards the frame and pointing into the pane.
// Each jittered cell grows one, or none where the glass is warm. As the pane cools the
// threshold falls, so ferns lengthen from their roots instead of appearing at once.
fn rime(p: vec2f, offset: f32, scale: f32, warp: f32) -> f32 {
    let q = (p + offset) / scale + vec2f(0.19 * sin(p.y / 51.0), 0.25 * sin(p.x / 63.0));
    let cell = floor(q);
    let centre = (cell + 0.5) * scale - offset;
    let seed = hash(cell);
    let presence = 0.02 + 1.05 * frame(centre) - 0.95 * warmthAt(centre) + 0.3 * (1.0 - ice.lantern.w);
    let growth = smoothstep(seed * 0.8, seed * 0.8 + 0.3, presence);
    if (growth <= 0.0) { return 0.0; }
    let inward = vec2f(1.0 / (centre.x + 24.0) - 1.0 / (ice.view.x - centre.x + 24.0),
                       1.0 / (centre.y + 24.0) - 1.0 / (ice.view.y - centre.y + 24.0));
    let turn = atan2(inward.y, inward.x + 0.00001) + (hash(cell + 9.1) - 0.5) * 2.4;
    let axis = vec2f(cos(turn), sin(turn));
    let v = (fract(q) - 0.5) * scale;
    let reach = scale * (0.5 + 0.38 * hash(cell + 4.7)) * growth;
    let along = dot(v, axis) + 0.41 * scale;
    let t = along / reach;
    if (t < 0.0 || t > 1.0) { return 0.0; }
    let across = abs(dot(v, vec2f(-axis.y, axis.x)) + warp * 2.5 + (seed - 0.5) * 0.3 * along * t);
    let taper = 0.36 * reach * (1.0 - t) * smoothstep(0.0, 0.16, t) + 0.6;
    let pitch = max(3.4, scale * 0.07);
    let branch = abs(fract((along - across * 0.78) / pitch) - 0.5) * pitch;
    let needles = 1.0 - smoothstep(0.0, 0.95, min(across, branch));
    let edge = max(abs(fract(q).x - 0.5), abs(fract(q).y - 0.5));
    return needles * (1.0 - smoothstep(taper * 0.75, taper, across)) * (1.0 - smoothstep(0.43, 0.5, edge));
}

// One long feather that reaches across the warm patch and half hides the wick.
fn feather(p: vec2f, unit: f32) -> f32 {
    let q = (p - ice.pane.xy) / unit - vec2f(-0.95, 0.62);
    let along = clamp(dot(q, vec2f(0.84, -0.54)), 0.0, 1.5);
    let side = dot(q, vec2f(0.54, 0.84)) + 0.07 * sin(along * 4.0);
    let barb = abs(fract((along * unit - abs(side) * unit * 0.8) / 5.5) - 0.5) * 5.5;
    let spread = 0.2 * smoothstep(0.0, 0.3, along) * (1.0 - along / 1.5) + 0.012;
    let shape = (1.0 - smoothstep(0.0, 1.1, min(abs(side) * unit, barb))) * (1.0 - smoothstep(spread * 0.6, spread, abs(side)));
    return shape * step(0.001, along) * (1.0 - smoothstep(1.35, 1.5, along));
}

fn sampleScene(uv: vec2f, lod: f32) -> vec3f {
    let texel = 0.5 / vec2f(textureDimensions(page));
    return decode(textureSampleLevel(page, linearSampler, clamp(uv, texel, 1.0 - texel), lod).rgb);
}

// Trilinear taps on a small ring hide the bilinear diamonds of the high mip levels.
fn sampleBlur(uv: vec2f, lod: f32, taps: f32) -> vec3f {
    var color = sampleScene(uv, lod);
    if (taps < 1.5 || lod < 0.75) { return color; }
    let radius = 0.7 * exp2(lod) / vec2f(textureDimensions(page));
    let turn = hash(floor(uv * vec2f(textureDimensions(page)))) * 6.283185;
    for (var k = 0.0; k < taps; k += 1.0) {
        let angle = turn + k * 6.283185 / taps;
        color += sampleScene(uv + radius * vec2f(cos(angle), sin(angle)), lod);
    }
    return color / (taps + 1.0);
}

@fragment fn fs_main(@location(0) uv: vec2f) -> @location(0) vec4f {
    let size = ice.view.xy;
    let p = uv * size;
    let unit = ice.pane.z;
    let focus = ice.eye.z;
    let quality = ice.eye.w;
    let light = ice.lantern.z;
    let heat = ice.lantern.w;
    let pixel = max(fwidth(p), vec2f(0.001));

    let broad = noise(p / 190.0 + 3.7);
    let drift = noise(p / 86.0);
    let ripple = noise(p / 24.0 + drift);
    let veins = noise(p / 6.5 + drift * 4.0);
    // Large ferns grow in from the frame, smaller ones between them at higher quality.
    var crystal = rime(p, 17.0, 150.0, veins);
    if (quality > 0.5) { crystal = max(crystal, 0.8 * rime(p, 43.0, 84.0, drift)); }
    let plume = feather(p, unit);

    // Frost is thick and white in the corners and thinned by the flame's warmth at the centre.
    let border = min(p, size - p);
    let corner = 1.0 - smoothstep(0.0, 0.42, min(border.x, border.y) / min(size.x, size.y)
        + 0.2 * (broad - 0.5) + 0.07 * (ripple - 0.5));
    let away = distance(p, ice.pane.xy) / unit;
    let warmth = warmthAt(p);
    let density = clamp(0.58 + 0.26 * (1.0 - heat) + 0.66 * corner * corner + 0.26 * (broad - 0.5) + 0.07 * (ripple - 0.5)
        + 0.16 * smoothstep(1.2, 4.0, away) - 0.66 * warmth + 0.5 * plume * (0.4 + 0.6 * heat) + 0.2 * crystal, 0.07, 1.0);

    // Crystals cut into the wet edge, so a cooling track closes from their tips inward.
    let melted = thaw(p);
    // A quick stroke leaves half-wet streaks along its travel; a slow one clears the glass.
    let water = smoothstep(0.3, 0.7, melted * 1.2 - 0.2 * crystal * (1.0 - melted)
        + 0.14 * (ripple - 0.5) + (0.02 + 0.12 * melted * (1.0 - melted)) * (veins - 0.5));
    let amount = ice.view.z * density * (1.0 - water);

    // Height: frost relief, a narrow lip where the track is half wet, and water pushed ahead of the finger.
    let lip = pow(4.0 * water * (1.0 - water), 2.0);
    let ahead = p - ice.stroke.xy;
    let reach = length(ahead);
    let push = ice.touch.x * exp(-reach * reach / 3600.0) * max(dot(ahead / max(reach, 0.001), ice.stroke.zw), 0.0);
    let bow = ice.touch.x * exp(-dot(ahead - ice.stroke.zw * 26.0, ahead - ice.stroke.zw * 26.0) / 420.0);
    let ring = ice.touch.y * exp(-pow((reach - ice.touch.z) / 16.0, 2.0));
    let h = amount * (4.0 * drift + 0.72 * ripple + 0.3 * veins) * (0.7 + 0.5 * corner)
        + ice.view.z * lip * (1.7 + 2.6 * push + 1.8 * ring) + 2.6 * bow - water * 1.6;
    let slope = vec2f(dpdx(h), dpdy(h)) / pixel;
    let normal = normalize(vec3f(-slope * (1.3 + 1.2 * amount), 1.0));
    let bent = normal.xy * (amount + ice.view.z * lip * 0.9 + bow) * 17.0 / size;

    // The mip level follows frost density and focus. Clear glass reaches level zero once the
    // eye settles on the wick; thick crystals always keep some blur.
    let veil = min(1.0, amount * ice.view.w * (1.1 + 0.3 * broad + 0.1 * ripple + 1.5 * corner));
    let lod = max((1.0 - focus) * 0.7 * ice.view.z * (1.0 - 0.6 * water), veil * 5.6 + smoothstep(0.3, 0.6, veil) * 0.8);
    let taps = select(select(1.0, 4.0, quality > 0.5), 7.0, quality > 1.5);
    var color = sampleBlur(uv + bent, lod, taps);

    // Drops stay on the pane. Each one reads a wide patch of the scene upside down around its
    // centre, so the flame inside moves against the flame outside.
    var bead = 0.0;
    var glint = vec3f(0);
    for (var k = 0; k < i32(ice.pane.w); k++) {
        let drop = ice.drops[k];
        let radius = drop.z * drop.w;
        let d = p - drop.xy;
        let r = length(d) / max(radius, 0.01);
        if (r < 1.0) {
            let dome = sqrt(1.0 - r * r);
            // A drop is a tiny wide lens: it gathers about a lantern's width of the scene.
            let wide = (150.0 + 4.0 * radius) / max(radius, 0.01);
            let inside = sampleScene((drop.xy - d * wide * (0.55 + 0.45 * r * r)) / size, 3.4 - focus);
            let cover = 1.0 - smoothstep(0.86, 1.0, r);
            color = mix(color, inside * (1.1 + 0.5 * dome) + COOL * 0.012, cover);
            bead = max(bead, cover);
            // A thin bright rim on the far side of each light, and a darker one towards it.
            let edge = smoothstep(0.62, 0.96, r) * cover;
            let towards = normalize(ice.lantern.xy - drop.xy + vec2f(0.001));
            glint += edge * (WARM * light * 0.7 * max(dot(d / max(length(d), 0.001), -towards), 0.0)
                + COOL * (0.04 + 0.22 * max(dot(d / max(length(d), 0.001), vec2f(0.5, 0.86)), 0.0)));
            glint += COOL * 0.55 * cover * (1.0 - smoothstep(0.0, select(0.16, 0.22, quality > 0.5),
                length(d / max(radius, 0.01) + vec2f(0.38, 0.42))));
        }
    }

    // Frost scatters the light behind it: amber near the flame, grey-blue everywhere else.
    let scattered = sampleScene(uv + bent, 6.0);
    let towardsWick = normalize(vec3f(ice.lantern.xy - p, 150.0));
    let soften = 1.0 - 0.7 * focus;
    let frostLight = scattered * 1.25 + COOL * (0.05 + 0.07 * density + 0.1 * corner * corner)
        + WARM * light * 0.05 * exp(-away * away / 6.0);
    let opacity = clamp(veil * 0.72 + amount * 0.03, 0.0, 1.0) * (1.0 - bead);
    color = mix(color, frostLight, opacity);
    let frosted = amount * ice.view.w * (1.0 - bead);
    let needles = frosted * (crystal + 1.6 * plume);
    color += needles * soften * (COOL * 0.09 + scattered * 0.6);
    // A few crystals flash towards the eye: warm ones near the flame, cold ones anywhere. They
    // trade places as the eye moves.
    if (quality > 0.5) {
        let mote = floor(p / 26.0);
        let home = (mote + 0.2 + 0.6 * vec2f(hash(mote + 2.0), hash(mote + 3.0))) * 26.0;
        let flash = 0.5 + 0.5 * sin(dot(ice.eye.xy, vec2f(hash(mote + 4.0), hash(mote + 8.0)) - 0.5) * 50.0 + 30.0 * hash(mote + 6.0));
        let spark = 1.0 - smoothstep(0.0, 0.8 + 0.7 * hash(mote + 7.0), distance(p, home));
        color += frosted * soften * spark * spark * flash * step(0.55, hash(mote))
            * (COOL * 0.35 + WARM * light * 0.6 * exp(-away * away / 5.0));
    }

    // The wet lip mirrors the wick. That warm line goes out with the flame; the cold one stays.
    let wet = ice.view.z * lip * lip * (1.0 - bead);
    let warmShine = pow(max(dot(normal, normalize(towardsWick + vec3f(0, 0, 1))), 0.0), 26.0);
    let coldShine = pow(max(dot(normal, normalize(vec3f(-0.42, -0.6, 0.68))), 0.0), 18.0);
    var shine = WARM * light * warmShine * 0.45 / (1.0 + away * away * 0.12) + COOL * coldShine * 0.22;
    if (quality > 0.5) {
        shine += COOL * 0.12 * pow(1.0 - normal.z, 2.0);
    }
    color += wet * shine * (1.0 + 0.8 * ring) + glint;

    let cell = floor(uv * vec2f(textureDimensions(page)));
    let dither = (hash(cell) + hash(cell + 31.7) - 1.0) / 255.0;
    return vec4f(clamp(encode(color) + dither, vec3f(0), vec3f(1)), 1.0);
}
