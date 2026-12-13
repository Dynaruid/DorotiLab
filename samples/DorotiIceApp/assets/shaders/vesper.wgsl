// Vesper: the far artwork, the lantern and the sill, all seen from one eye position.
// Lengths are logical pixels in window space, or lantern units around the wick tip (y down).
struct Vesper {
    view: vec4f,    // logical width, height, artwork margin, lantern unit
    eye: vec4f,     // view x, view y, focus on the wick, dither on the final output
    lantern: vec4f, // wick x, wick y at the centre view, flame light, dark adaptation
    motion: vec4f,  // flame clock, snowfall clock, quality, snowfall amount
    shift: vec4f,   // travel at full view: far layer, lantern, front sill; far shore y
}
@group(0) @binding(0) var artwork: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;
@group(1) @binding(0) var<uniform> scene: Vesper;

const WARM = vec3f(1.0, 0.55, 0.16);
const BRASS = vec3f(1.0, 0.66, 0.27);
const COOL = vec3f(0.60, 0.74, 0.92);
// Satin enamel, close to black, and polished brass for the burner.
const ENAMEL = vec3f(0.010, 0.017, 0.023);
const GILT = vec3f(0.30, 0.165, 0.038);
const MOON = vec3f(-0.50, -0.60, 0.62);
const GLOBE_Y = -0.22;
const GLOBE_H = 0.80;
const GLOBE_R = 0.66;
const FLAME_Y = -0.2;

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

// Both passes share one transfer curve, so the second pass undoes exactly what this one stores.
fn decode(c: vec3f) -> vec3f { return pow(max(c, vec3f(0)), vec3f(2.2)); }
fn encode(c: vec3f) -> vec3f { return pow(clamp(c, vec3f(0), vec3f(1)), vec3f(1.0 / 2.2)); }

// Highlights roll off instead of clipping, so the flame keeps its colour up to the core.
fn shoulder(c: vec3f) -> vec3f {
    let over = max(c - 0.72, vec3f(0));
    return min(c, vec3f(0.72)) + 0.28 * (1.0 - exp(-over / 0.28));
}

// The artwork carries a margin on every side for parallax and refraction.
fn artworkAt(q: vec2f) -> vec3f {
    let uv = (q + scene.view.z) / (scene.view.xy + 2.0 * scene.view.z);
    let texel = 0.5 / vec2f(textureDimensions(artwork));
    return decode(textureSampleLevel(artwork, linearSampler, clamp(uv, texel, 1.0 - texel), 0.0).rgb);
}

// With the eye focused on the wick the distance softens by a few pixels. Five taps are enough
// for that, so this pass keeps a single-level input.
fn far(q: vec2f, blur: f32) -> vec3f {
    if (blur < 0.02) { return artworkAt(q); }
    let r = blur * 2.2;
    return (2.0 * artworkAt(q) + artworkAt(q + vec2f(r, 0.4 * r)) + artworkAt(q - vec2f(r, 0.4 * r))
        + artworkAt(q + vec2f(-0.4 * r, r)) + artworkAt(q + vec2f(0.4 * r, -r))) / 6.0;
}

fn sdBox(p: vec2f, b: vec2f, r: f32) -> f32 {
    let d = abs(p) - b + r;
    return length(max(d, vec2f(0))) + min(max(d.x, d.y), 0.0) - r;
}

fn sdSegment(p: vec2f, a: vec2f, b: vec2f) -> f32 {
    let pa = p - a;
    let ba = b - a;
    return length(pa - ba * clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0));
}

// Symmetric trapezoid between two heights; p.x is already mirrored.
fn sdTaper(p: vec2f, top: f32, bottom: f32, topHalf: f32, bottomHalf: f32) -> f32 {
    let t = clamp((p.y - top) / (bottom - top), 0.0, 1.0);
    return max(p.x - mix(topHalf, bottomHalf, t), abs(p.y - 0.5 * (top + bottom)) - 0.5 * (bottom - top));
}

// A blown globe, open at both ends and widest just below its middle.
fn globeRadius(y: f32) -> f32 {
    let t = clamp((y - GLOBE_Y) / GLOBE_H, -1.0, 1.0);
    return mix(mix(0.37, 0.43, step(0.0, t)), GLOBE_R, pow(1.0 - t * t, 0.42));
}

fn sdGlobe(l: vec2f) -> f32 {
    return max(abs(l.x) - globeRadius(l.y), abs(l.y - GLOBE_Y) - GLOBE_H);
}

// The nearest metal part: its distance, the half width it has as a turned shape (0 for parts
// that are round across their own axis), the radius its edges are rounded by, and its finish
// (0 enamel, 1 tube, 2 brass).
struct Part { d: f32, girth: f32, bevel: f32, finish: f32 }

fn nearer(a: Part, d: f32, girth: f32, bevel: f32, finish: f32) -> Part {
    if (d < a.d) { return Part(d, girth, bevel, finish); }
    return a;
}

// Hood, collar, tank and the two side tubes. Everything here hides what is behind it.
fn metal(l: vec2f) -> Part {
    let a = vec2f(abs(l.x), l.y);
    var m = Part(sdTaper(a, -1.36, -1.02, 0.29, 0.41), mix(0.29, 0.41, clamp((l.y + 1.36) / 0.34, 0.0, 1.0)), 0.03, 0.0);
    m = nearer(m, sdBox(a - vec2f(0, -1.40), vec2f(0.47, 0.035), 0.03), 0.47, 0.03, 0.0);
    let lift = clamp((-1.43 - l.y) / 0.20, 0.0, 1.0);
    m = nearer(m, max(length((a - vec2f(0, -1.43)) / vec2f(0.27, 0.20)) - 1.0, a.y + 1.43) * 0.2,
        0.27 * sqrt(max(1.0 - lift * lift, 0.04)), 0.12, 0.0);
    m = nearer(m, sdBox(a - vec2f(0, 0.68), vec2f(0.47, 0.10), 0.03), 0.47, 0.03, 2.0);
    m = nearer(m, sdBox(a - vec2f(0, 0.585), vec2f(0.53, 0.022), 0.02), 0.53, 0.02, 2.0);
    m = nearer(m, sdBox(a - vec2f(0, 1.14), vec2f(0.98, 0.36), 0.26), 0.98, 0.26, 0.0);
    m = nearer(m, sdSegment(a, vec2f(0.99, 1.02), vec2f(1.05, -0.92)) - 0.075, 0.0, 0.075, 1.0);
    m = nearer(m, sdSegment(a, vec2f(1.05, -0.92), vec2f(0.86, -1.26)) - 0.075, 0.0, 0.075, 1.0);
    m = nearer(m, sdSegment(a, vec2f(0.86, -1.26), vec2f(0.36, -1.33)) - 0.07, 0.0, 0.07, 1.0);
    m = nearer(m, sdSegment(l, vec2f(0.47, 0.70), vec2f(0.70, 0.70)) - 0.018, 0.0, 0.018, 2.0);
    return nearer(m, length(l - vec2f(0.72, 0.70)) - 0.06, 0.0, 0.06, 2.0);
}

// The bail handle and the wire that crosses the globe.
fn sdWire(l: vec2f) -> f32 {
    let c = l - vec2f(0, -0.86);
    let handle = max(abs(length(c / vec2f(1.08, 1.50)) - 1.0) * 1.08 - 0.016, c.y);
    return min(handle, sdSegment(vec2f(abs(l.x), l.y), vec2f(0, -0.68), vec2f(1.03, -0.74)) - 0.011);
}

// Rooted on the wick. A slow lean tilts the whole flame; a faster wobble climbs it and grows
// towards the tip. Colour follows temperature: a blue cup at the wick, a dim cone of unburnt
// vapour above it, the bright body, and a thin translucent tip.
fn flame(l: vec2f, light: f32, clock: f32) -> vec4f {
    let reach = (0.13 + 0.44 * light) * (0.93 + 0.14 * noise(vec2f(clock * 1.7, 3.1)));
    let s = (0.02 - l.y) / reach;
    if (s < -0.08 || s > 1.12) { return vec4f(0); }
    let along = clamp(s, 0.0, 1.0);
    let lean = (noise(vec2f(clock * 0.9, 11.0)) - 0.5) * 0.12;
    let wobble = (noise(vec2f(along * 2.4 - clock * 2.1, 5.0)) - 0.5) * 0.07;
    let girth = 0.2 * (0.5 + 0.5 * light) * sqrt(along) * pow(1.0 - along, 0.75) + 0.004;
    let x = (l.x - (lean * along + wobble * along) * along) / girth;
    let ax = abs(x);
    let heat = 1.0 - smoothstep(0.0, 0.95, length(vec2f(x * 1.15, (along - 0.38) * 2.0)));
    var color = mix(vec3f(1.0, 0.30, 0.03), vec3f(1.0, 0.60, 0.16), smoothstep(0.0, 0.45, heat));
    color = mix(color, vec3f(1.0, 0.90, 0.62), smoothstep(0.35, 0.85, heat)) * (1.3 + 3.2 * heat);
    let cone = (1.0 - smoothstep(0.0, 0.6, ax)) * (1.0 - smoothstep(0.03, 0.27, along));
    color *= 1.0 - 0.5 * cone;
    let cup = (1.0 - smoothstep(0.0, 0.17, along)) * (0.3 + 0.7 * smoothstep(0.15, 0.9, ax));
    color = mix(color, vec3f(0.09, 0.24, 0.95), 0.85 * cup);
    let body = (1.0 - smoothstep(0.5, 1.0, ax)) * smoothstep(-0.05, 0.03, s) * (1.0 - smoothstep(0.88, 1.06, s));
    return vec4f(color, body * (1.0 - 0.4 * smoothstep(0.6, 1.0, along)) * smoothstep(0.0, 0.07, light));
}

// Sparse flakes in window space. The cell seed decides whether a cell carries one.
fn snowfall(p: vec2f, clock: f32, cell: f32, speed: f32, radius: f32) -> f32 {
    let q = (p - vec2f(sin(clock * 0.37 + cell) * 14.0, clock * speed)) / cell;
    let id = floor(q);
    if (hash(id) > 0.3) { return 0.0; }
    let centre = 0.2 + 0.6 * vec2f(hash(id + 7.3), hash(id + 19.1));
    return 1.0 - smoothstep(radius * 0.35, radius, length((fract(q) - centre) * cell));
}

// What of the flame's light reaches the sill at ground point g (lantern units, the flame
// standing over the origin): the tank keeps a disc dark, the two tubes throw soft wedges.
fn pool(g: vec2f) -> f32 {
    let reach = length(g);
    var open = smoothstep(0.8, 1.35, reach);
    let ray = g / max(reach, 0.001);
    for (var side = -1.0; side < 2.0; side += 2.0) {
        let tube = vec2f(side * 1.02, 0.0);
        let off = abs(ray.x * tube.y - ray.y * tube.x);
        let width = 0.075 + 0.16 * max(reach - 1.02, 0.0);
        open *= 1.0 - 0.7 * (1.0 - smoothstep(width * 0.5, width * 1.6, off)) * step(0.0, dot(ray, tube)) * smoothstep(1.0, 1.12, reach);
    }
    return open;
}

@fragment fn fs_main(@location(0) uv: vec2f) -> @location(0) vec4f {
    let size = scene.view.xy;
    let unit = scene.view.w;
    let p = uv * size;
    let eye = vec2f(scene.eye.x, scene.eye.y * 0.5);
    let focus = scene.eye.z;
    let light = scene.lantern.z;
    let quality = scene.motion.z;
    let clock = scene.motion.x;
    // Eyes adapted to the flame read the moonlit distance darker and flatter.
    let exposure = mix(0.52, 1.55, scene.lantern.w);
    let l = (p - scene.lantern.xy - eye * scene.shift.y) / unit;
    let aa = size.x / f32(textureDimensions(artwork).x) / unit;
    let toFlame = l - vec2f(0, FLAME_Y);
    let glow = dot(toFlame, toFlame);

    // The globe is a surface of revolution: its normal comes from the profile. It bends what is
    // behind it, almost nothing in the middle and most at both rims, and warm air over the
    // flame makes that picture waver.
    let dGlobe = sdGlobe(l);
    let glass = 1.0 - smoothstep(-aa, aa, dGlobe);
    let t = clamp(l.x / globeRadius(l.y), -1.0, 1.0);
    let v = clamp((l.y - GLOBE_Y) / GLOBE_H, -1.0, 1.0);
    let swell = (globeRadius(l.y + 0.02) - globeRadius(l.y - 0.02)) / 0.04;
    let dome = normalize(vec3f(t, -swell * (1.0 - 0.5 * t * t), sqrt(max(1.0 - t * t, 0.0)) + 0.06));
    let rim = t * t * t * t;
    var bend = vec2f(-0.22 * t * rim, -0.085 * rim) * unit * glass;
    let above = smoothstep(0.05, -0.5, l.y) * (1.0 - smoothstep(0.1, 0.5, abs(l.x))) * glass * light;
    bend += vec2f(noise(vec2f(l.x * 6.0, l.y * 4.0 + clock * 2.4)) - 0.5, 0.0) * 0.02 * unit * above;
    // The lens sits on the lantern, so the distance is never quite sharp.
    let q = p - eye * scene.shift.x + bend;
    var color = far(q, 0.4 + focus) * exposure;
    color = pow(color, vec3f(mix(1.1, 0.94, scene.lantern.w)));

    // Above the forest a few stars breathe; mist drifts along the shore and lies on the ice.
    let rise = (scene.shift.w - q.y) / unit;
    let cell = floor(q / 40.0);
    let centre = (cell + 0.2 + 0.6 * vec2f(hash(cell + 2.0), hash(cell + 3.0))) * 40.0;
    let twinkle = 0.6 + 0.4 * sin(scene.motion.y * (1.0 + 1.6 * hash(cell + 5.0)) + 40.0 * hash(cell + 9.0));
    let disc = 1.0 - smoothstep(0.0, 1.0 + 1.2 * hash(cell + 7.0), length(q - centre));
    color += COOL * 0.5 * exposure * disc * disc * twinkle * step(0.55, hash(cell)) * smoothstep(0.8, 1.4, rise);
    let drift = noise(vec2f(q.x / (1.7 * unit) + scene.motion.y * 0.013, rise * 2.6))
        * noise(vec2f(q.x / (0.6 * unit) - scene.motion.y * 0.021, rise * 5.0 + 4.0));
    let bank = exp(-pow((rise - 0.16) / 0.24, 2.0)) + 0.6 * exp(-pow((rise + 0.1) / 0.14, 2.0));
    color += COOL * (0.045 * exposure + 0.01) * bank * drift * 2.2;

    // Flakes fall between the lake and the lantern, so metal and snow drawn later cover them.
    // The nearest ones are large and far out of focus.
    var flakes = snowfall(p - eye * scene.shift.x * 0.7, scene.motion.y, 150.0, 22.0, 1.6)
        + snowfall(p - eye * scene.shift.x * 0.5 + 61.0, scene.motion.y, 230.0, 31.0, 2.3);
    if (quality > 0.5) {
        flakes += 0.22 * snowfall(p - eye * scene.shift.y + 127.0, scene.motion.y, 390.0, 47.0, 7.0);
    }
    color += scene.motion.w * flakes * (COOL * 0.16 * exposure + WARM * light * 0.5 * exp(-dot(l, l) * 0.35));

    // The sill behind and under the lantern shares the lantern's travel, so the base never floats.
    let back = 1.22 - 0.035 * l.x + 0.03 * sin(l.x * 1.3 + 0.7);
    let ground = vec2f(l.x, (l.y - 1.44) * 3.4);
    let reach = length(ground);
    if (l.y > back) {
        var snow = COOL * (0.062 + 0.05 * exp(-(l.y - back) / 0.05)) * exposure;
        snow += WARM * light * (0.5 * exp(-reach * reach / 1.7) * pool(ground) + 0.004);
        snow *= mix(0.4, 1.0, smoothstep(0.55, 1.5, reach));
        color = mix(color, snow, smoothstep(0.0, aa * 2.0, l.y - back));
    }

    // Inside the glass: the burner, the wick and the flame. Thick glass at the rims takes a
    // little light and leaves a faint green; smoke has dulled the top.
    var inside = color * mix(vec3f(0.93, 0.97, 1.0), vec3f(0.64, 0.76, 0.73), rim);
    inside *= 1.0 - 0.3 * smoothstep(-0.45, -1.0, l.y);
    let burner = min(sdTaper(vec2f(abs(l.x), l.y), 0.10, 0.52, 0.13, 0.31), sdBox(l - vec2f(0, 0.5), vec2f(0.36, 0.1), 0.02));
    let cone = clamp(l.x / mix(0.13, 0.31, clamp((l.y - 0.10) / 0.42, 0.0, 1.0)), -1.0, 1.0);
    let round = sqrt(max(1.0 - cone * cone, 0.0));
    var brass = GILT * (light * (0.10 + 1.3 * exp(-(l.y - 0.1) / 0.07)) * (0.25 + 0.75 * round)
        + COOL * exposure * (0.02 + 0.09 * pow(max(0.8 * round - 0.5 * cone, 0.0), 6.0)));
    brass += BRASS * light * 0.35 * exp(-pow((cone + 0.12) / 0.16, 2.0)) * exp(-(l.y - 0.1) / 0.22);
    inside = mix(inside, brass, 1.0 - smoothstep(-aa, aa, burner));
    let wick = sdBox(l - vec2f(0, 0.06), vec2f(0.075, 0.065), 0.012);
    let weave = 0.5 + 0.5 * sin(l.x * 150.0 + sin(l.y * 95.0) * 1.3) * sin(l.y * 120.0);
    let fibre = mix(0.75, 0.35 + 0.95 * weave, 0.4 + 0.6 * focus);
    let char = smoothstep(0.045, -0.005, l.y);
    let cloth = vec3f(0.30, 0.26, 0.20) * fibre * (0.04 * exposure + 0.3 * light) * (1.0 - 0.8 * char) + WARM * light * char * 0.35;
    inside = mix(inside, cloth, 1.0 - smoothstep(-aa, aa, wick));
    let fire = flame(l, light, clock);
    inside = mix(inside, fire.rgb, fire.a);
    // The flame's own bloom: a tight core, a wide soft body and a long faint tail.
    inside += WARM * light * (0.30 * exp(-glow / 0.07) + 0.05 * exp(-glow / 0.5) + 0.010 / (0.25 + glow));
    // Where the globe narrows to its necks the glass turns towards the flame and lights up.
    inside += WARM * light * 0.12 * exp(-pow((abs(v) - 0.95) / 0.05, 2.0)) * (1.0 - 0.7 * t * t);
    // Reflections ride on the curved surface. Fresnel brightens the rims with sky above and
    // lit snow below; one long soft streak slides with the eye and a thinner one answers on
    // the far side; the flame shows twice near the rims. The cold ones stay when it is out.
    let fresnel = 0.04 + 0.96 * pow(1.0 - dome.z, 5.0);
    let mirror = vec3f(2.0 * dome.z * dome.xy, 2.0 * dome.z * dome.z - 1.0);
    inside += fresnel * (COOL * 0.10 * exposure * smoothstep(0.5, -0.6, mirror.y)
        + WARM * light * 0.08 * smoothstep(0.1, 0.9, mirror.y));
    let pane = smoothstep(1.0, 0.55, abs(v));
    let streak = exp(-pow((t + 0.56 - 0.26 * scene.eye.x) / 0.05, 2.0))
        + 0.35 * exp(-pow((t - 0.72 - 0.16 * scene.eye.x) / 0.028, 2.0));
    inside += streak * pane * (COOL * 0.17 * exposure + WARM * light * 0.08);
    let ghost = vec2f(abs(t) - 0.6, (l.y - FLAME_Y) / (0.1 + 0.2 * light));
    inside += WARM * light * (0.26 + 0.12 * sign(-t)) * exp(-pow(ghost.x / 0.04, 2.0) - ghost.y * ghost.y);
    // The cut lips of the globe catch a thin line of light at both openings.
    let lip = exp(-pow((abs(l.y - GLOBE_Y) - GLOBE_H + 0.012) / 0.011, 2.0));
    inside += lip * (COOL * 0.08 * exposure + WARM * light * 0.25) * (0.5 + 0.5 * t * t);
    color = mix(color, inside, glass);

    // Metal. Turned parts take the normal of their cylinder, tubes and edges that of their
    // rounding. The moon lays one clean highlight down the left of every round part. The flame
    // lights only what faces it: the underside of the hood, the insides of the tubes and the
    // tank's shoulders past the burner plate.
    let part = metal(l);
    let slope = vec2f(metal(l + vec2f(0.012, 0)).d, metal(l + vec2f(0, 0.012)).d) - part.d;
    let outward = slope / max(length(slope), 0.0001);
    var tilt = outward * pow(clamp(1.0 + part.d / part.bevel, 0.0, 1.0), 1.5);
    if (part.girth > 0.0) {
        tilt.x = clamp(l.x / part.girth, -1.0, 1.0);
        tilt.y *= sqrt(max(1.0 - tilt.x * tilt.x, 0.0));
    }
    // Pressed beads run round the tank.
    let beadAt = select(1.38, 0.93, l.y < 1.15);
    let bead = step(part.finish, 0.5) * exp(-pow((l.y - beadAt) / 0.02, 2.0));
    tilt.y = clamp(tilt.y + 0.6 * bead * clamp((l.y - beadAt) / 0.02, -1.0, 1.0), -1.0, 1.0);
    let normal = normalize(vec3f(tilt, sqrt(max(1.0 - dot(tilt, tilt), 0.02))));
    let spot = vec3f(l, max(part.girth, part.bevel) * normal.z);
    let toWick = vec3f(0.0, FLAME_Y - 0.1, 0.0) - spot;
    let wickward = toWick / max(length(toWick), 0.001);
    // The burner plate hides the flame from the middle of the tank.
    let seen = mix(1.0, smoothstep(0.55, 0.8, abs(l.x)), step(0.62, l.y)) * (1.0 - smoothstep(0.86, 1.3, l.y));
    let warmth = light * seen / (0.3 + dot(toWick, toWick));
    let gilt = step(1.5, part.finish);
    let albedo = mix(ENAMEL, GILT, gilt);
    let moonHalf = normalize(MOON + vec3f(0, 0, 1));
    let wickHalf = normalize(wickward + vec3f(0, 0, 1));
    let facing = max(dot(normal, wickward), 0.0);
    var tin = albedo * (COOL * exposure * (0.10 * max(dot(normal, MOON), 0.0) + 0.014 * (0.6 - 0.4 * normal.y))
        + WARM * (2.4 * warmth * facing + light * (0.03 * max(normal.y, 0.0) + 0.008 + 0.25 * gilt)));
    let gloss = mix(44.0, 20.0, gilt);
    tin += mix(COOL, BRASS, 0.6 * gilt) * exposure * (0.085 * pow(max(dot(normal, moonHalf), 0.0), gloss)
        + 0.012 * pow(max(dot(normal, moonHalf), 0.0), 5.0));
    tin += mix(WARM, BRASS, gilt) * warmth * (0.5 * pow(max(dot(normal, wickHalf), 0.0), gloss * 0.5) + 0.35 * pow(facing, 3.0));
    let grazing = pow(1.0 - normal.z, 3.0);
    tin += grazing * (COOL * 0.022 * exposure * (0.5 - 0.5 * normal.y) + WARM * light * 0.03 * max(normal.y, 0.0));
    // Air holes round the burner collar glow from inside.
    let turn = asin(clamp(l.x / 0.47, -1.0, 1.0));
    let hole = (1.0 - smoothstep(0.016, 0.026, length(vec2f((fract(turn * 3.2 + 0.5) - 0.5) / 3.2 * 0.47 * cos(turn), l.y - 0.69))))
        * gilt * step(abs(l.x), 0.44) * step(abs(l.y - 0.69), 0.06);
    tin = mix(tin, vec3f(0.002) + vec3f(1.0, 0.60, 0.2) * light * (0.55 + 0.1 * noise(vec2f(clock * 2.0, 1.0))), hole);
    // A veil of bloom keeps the metal from cutting a hard hole in the glow.
    tin += WARM * light * 0.004 * exp(-glow / 1.2);
    color = mix(color, tin, 1.0 - smoothstep(-aa, aa, part.d));
    let dWire = sdWire(l);
    let wireShine = pow(clamp(1.0 + dWire / 0.014, 0.0, 1.0), 2.0);
    color = mix(color, vec3f(0.004, 0.005, 0.006) + COOL * 0.05 * exposure * wireShine
        + BRASS * light * (0.05 + 0.16 * wireShine) * exp(-glow / 0.5), 1.0 - smoothstep(-aa, aa, dWire));

    // Snow rests on what faces up: the hood, the tube bends and the tank shoulders. Each cap is
    // one soft mound, lighter on top and blue underneath.
    let pile = 0.035 + 0.04 * noise(vec2f(l.x * 5.0, 4.0));
    let shelf = max(max(1.0 - smoothstep(-1.36, -1.26, l.y), step(0.5, abs(l.x)) * (1.0 - smoothstep(-0.95, -0.85, l.y))),
        step(0.56, abs(l.x)) * smoothstep(0.66, 0.74, l.y) * (1.0 - smoothstep(0.92, 1.0, l.y)));
    let lifted = metal(l + vec2f(0, pile)).d;
    let cap = shelf * (1.0 - smoothstep(-aa, aa, lifted)) * smoothstep(-aa, aa, part.d);
    let crown = smoothstep(0.0, pile * 0.8, -lifted);
    color = mix(color, COOL * mix(0.09, 0.24, crown) * exposure + WARM * light * 0.07 * exp(-glow / 1.2), cap);
    // Bloom over everything near the flame, and at higher quality the faint horizontal streak
    // a lens draws through a bright point.
    color += WARM * light * 0.011 * exp(-glow / 1.3);
    if (quality > 0.5) {
        color += WARM * light * 0.035 * exp(-abs(toFlame.y + 0.1) / 0.03) / (1.0 + 2.2 * toFlame.x * toFlame.x);
    }

    // The ridge nearest the glass travels least and covers the foot of the tank.
    let f = (p - scene.lantern.xy - eye * scene.shift.z) / unit;
    let ridge = 1.37 - 0.24 * smoothstep(0.4, 3.6, -f.x) + 0.11 * smoothstep(0.0, 3.2, f.x)
        + 0.045 * sin(f.x * 0.9 + 1.0) + 0.02 * noise(vec2f(f.x * 3.0, 9.0));
    if (f.y > ridge) {
        let depth = f.y - ridge;
        // Wind has left low ripples; their lit sides face the flame.
        let ripple = noise(vec2f(f.x * 2.2 + 0.6 * noise(f * 1.7), f.y * 9.0));
        var snow = COOL * (0.082 + 0.022 * (ripple - 0.5) + 0.07 * exp(-depth / 0.06)) * exposure;
        let open = pool(vec2f(f.x, (f.y - 1.44) * 3.4));
        snow += WARM * light * (0.24 * exp(-dot(f, f) * 0.45) * (0.8 + 0.4 * ripple) * mix(0.55, 1.0, open)
            + 0.3 * exp(-depth / 0.05 - f.x * f.x * 0.9));
        if (quality > 0.5) {
            // A few crystals flash, and trade places as the eye moves past them.
            let flake = floor(p / 22.0);
            let home = (flake + 0.2 + 0.6 * vec2f(hash(flake + 2.0), hash(flake + 3.0))) * 22.0;
            let flash = 0.5 + 0.5 * sin(dot(scene.eye.xy, vec2f(hash(flake + 4.0), hash(flake + 8.0)) - 0.5) * 50.0 + 30.0 * hash(flake + 6.0));
            let glint = 1.0 - smoothstep(0.0, 0.9 + 0.7 * hash(flake + 7.0), length(p - home));
            snow += (COOL * 0.35 * exposure + WARM * light * 0.7 * exp(-dot(f, f) * 0.4)) * glint * glint * flash * step(0.5, hash(flake));
        }
        color = mix(color, snow, smoothstep(0.0, aa * 2.5, depth));
    }

    // A lens darkens its corners a little.
    let corner = (uv - 0.5) * vec2f(1.0, size.y / size.x) * 2.0;
    color *= 1.0 - 0.28 * smoothstep(0.35, 1.25, dot(corner, corner));

    var encoded = encode(shoulder(color));
    if (scene.eye.w > 0.5) {
        // Triangular noise of at most one 8-bit step, added only where this pass is the last one.
        let texel = floor(uv * vec2f(textureDimensions(artwork)));
        encoded += (hash(texel) + hash(texel + 31.7) - 1.0) / 255.0;
    }
    return vec4f(clamp(encoded, vec3f(0), vec3f(1)), 1.0);
}
