@group(0) @binding(0) var page: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;

// The stone is a convex solid lying on the paper however it came to rest.
// Rays are followed in book space, x and y on the page and z above it, from
// the point of the paper under the stone's centre of mass. Lengths use the
// cut's design units: a step cut is 112 units wide, a brilliant 128.
struct Optics {
    center: vec4f,  // capture-local point of the paper under the stone, capture side, quality
    axes: vec4f,    // screen offsets of the book's x and y unit vectors there
    rise: vec4f,    // screen offset of one unit of height
    shape: vec4f,   // half sizes, brilliant, pixel ratio
    glass: vec4f,   // index above one, dispersion, unused, drop of the far surface
    dye: vec4f,     // absorption per logical pixel, coloured stone
    light: vec4f,   // unit vector towards the lamp in book space, intensity
    view: vec4f,    // rays per pixel, internal bounces, caustics
    right: vec4f,   // the cut's own x axis in book space, and x of its culet
    ahead: vec4f,   // its y axis, and y of the culet
    up: vec4f,      // its z axis, from culet to table, and the culet's height
}
@group(1) @binding(0) var<uniform> g: Optics;

struct Span { tin: f32, tout: f32, nin: vec3f, nout: vec3f }

fn cut(a: Span, n: vec3f, h: f32, o: vec3f, d: vec3f) -> Span {
    var s = a;
    let dn = dot(d, n);
    let gap = h - dot(o, n);
    if (dn < -0.000001) {
        let t = gap / dn;
        if (t > s.tin) { s.tin = t; s.nin = n; }
    } else if (dn > 0.000001) {
        let t = gap / dn;
        if (t < s.tout) { s.tout = t; s.nout = n; }
    } else if (gap < 0.0) {
        s.tin = 1000000.0;
    }
    return s;
}

// One side of the step cut: girdle, three crown steps and three pavilion steps.
fn stepSide(a: Span, m: vec2f, w: f32, o: vec3f, d: vec3f) -> Span {
    var s = cut(a, vec3f(m, 0.0), w, o, d);
    s = cut(s, vec3f(m*0.76604, 0.64279), w*0.76604 + 26.655, o, d);
    s = cut(s, vec3f(m*0.58779, 0.80902), (w-4.195)*0.58779 + 37.594, o, d);
    s = cut(s, vec3f(m*0.37461, 0.92718), (w-10.527)*0.37461 + 47.349, o, d);
    s = cut(s, vec3f(m*0.78801, -0.61566), w*0.78801 - 23.068, o, d);
    s = cut(s, vec3f(m*0.64279, -0.76604), (w-7.032)*0.64279 - 21.808, o, d);
    s = cut(s, vec3f(m*0.46175, -0.88701), (w-20.141)*0.46175 - 15.494, o, d);
    return s;
}

fn turn(m: vec2f, c: f32, s: f32) -> vec2f { return vec2f(m.x*c - m.y*s, m.x*s + m.y*c); }

// Upper girdle, girdle and lower girdle facets of the brilliant share an azimuth.
fn roundSide(a: Span, m: vec2f, o: vec3f, d: vec3f) -> Span {
    var s = cut(a, vec3f(m, 0.0), 62.770, o, d);
    s = cut(s, vec3f(m*0.56641, 0.82413), 68.683, o, d);
    s = cut(s, vec3f(m*0.52547, -0.85081), 1.334, o, d);
    return s;
}

fn unit() -> f32 { return select(g.shape.y/56.0, g.shape.x/64.0, g.shape.z > 0.5); }

fn culet() -> vec3f { return vec3f(g.right.w, g.ahead.w, g.up.w) / unit(); }
fn inward(v: vec3f) -> vec3f { return vec3f(dot(g.right.xyz, v), dot(g.ahead.xyz, v), dot(g.up.xyz, v)); }
fn outward(v: vec3f) -> vec3f { return g.right.xyz*v.x + g.ahead.xyz*v.y + g.up.xyz*v.z; }

// Where a ray in book space enters and leaves the stone. The facets are cut
// in the stone's own axes, z rising from the culet to the table.
fn hull(start: vec3f, along: vec3f) -> Span {
    let o = inward(start - culet());
    let d = inward(along);
    var s = Span(-1000000.0, 1000000.0, vec3f(0.0, 0.0, 1.0), vec3f(0.0, 0.0, 1.0));
    s = cut(s, vec3f(0.0, 0.0, -1.0), 0.0, o, d);
    if (g.shape.z > 0.5) {
        s = cut(s, vec3f(0.0, 0.0, 1.0), 55.2, o, d);
        var m = vec2f(1.0, 0.0);
        for (var k = 0; k < 8; k++) {
            s = cut(s, vec3f(m*0.47886, 0.87789), 65.938, o, d);
            s = cut(s, vec3f(m*0.51052, -0.85987), 0.687, o, d);
            s = cut(s, vec3f(turn(m, 0.92388, 0.38268)*0.29237, 0.95630), 62.647, o, d);
            s = roundSide(s, turn(m, 0.98079, 0.19509), o, d);
            s = roundSide(s, turn(m, 0.98079, -0.19509), o, d);
            m = turn(m, 0.70711, 0.70711);
        }
    } else {
        let a = g.shape.x / g.shape.y * 56.0;
        s = cut(s, vec3f(0.0, 0.0, 1.0), 54.668, o, d);
        var c = vec2f(1.0, 0.0);
        for (var j = 0; j < 4; j++) {
            s = stepSide(s, c, a*abs(c.x) + 56.0*abs(c.y), o, d);
            let k = vec2f(c.x - c.y, c.x + c.y) / vec2f(a, 56.0);
            let size = length(k);
            s = stepSide(s, k/size, 1.69/size, o, d);
            c = vec2f(-c.y, c.x);
        }
    }
    s.nin = outward(s.nin);
    s.nout = outward(s.nout);
    return s;
}

fn readLight(uv: vec2f, lod: f32) -> vec3f {
    let c = textureSampleLevel(page, linearSampler, uv, lod).rgb;
    return pow(c, vec3f(2.2));
}

// A dim room with one warm lamp, a cool window opposite and the reader's own shade.
fn room(d: vec3f, eye: vec3f, ground: vec3f) -> vec3f {
    let lamp = g.light.xyz;
    let window = normalize(vec3f(-lamp.x*0.8 + lamp.y*0.5, -lamp.y*0.8 - lamp.x*0.5, 0.62));
    let above = normalize(vec3f(lamp.y, -lamp.x, 2.4));
    var e = mix(vec3f(0.050, 0.046, 0.042), vec3f(0.30, 0.29, 0.275), smoothstep(-0.05, 0.95, d.z));
    // Shelves, a ceiling and dark corners: facets that face different parts of the room differ.
    let mottle = sin(d.x*5.3 + 1.7)*sin(d.y*4.7 - 0.6) + 0.5*sin(d.z*9.0 + d.x*3.0);
    e *= 0.50 + 1.05*smoothstep(-0.55, 0.65, mottle);
    e *= 1.0 - 0.85*smoothstep(0.90, 0.985, dot(d, eye));
    e += vec3f(0.80, 0.90, 1.0) * 1.25 * smoothstep(0.80, 0.95, dot(d, window));
    e += vec3f(1.0, 0.98, 0.95) * 0.75 * smoothstep(0.955, 0.985, dot(d, above));
    e += vec3f(1.0, 0.965, 0.90) * 8.0 * smoothstep(0.958, 0.988, dot(d, lamp));
    e *= g.light.w;
    return mix(e, ground*0.62, smoothstep(0.02, -0.16, d.z));
}

fn fresnel(c: f32, f0: f32) -> f32 {
    let m = 1.0 - clamp(c, 0.0, 1.0);
    let m2 = m*m;
    return f0 + (1.0 - f0)*m2*m2*m;
}

// Leaving the stone. n faces outward and c is the cosine to it.
fn bend(dir: vec3f, n: vec3f, c: f32, eta: f32) -> vec3f {
    let k = max(0.0, 1.0 - eta*eta*(1.0 - c*c));
    return eta*dir + (sqrt(k) - eta*c)*n;
}

fn paperUv(x: vec2f) -> vec2f {
    return (g.center.xy + mat2x2f(g.axes.xy, g.axes.zw)*(x*unit())) / g.center.z;
}

fn seen(pos: vec3f, t: vec3f, lod: f32, eye: vec3f, ground: vec3f) -> vec3f {
    if (t.z < -0.02) {
        var reach = t.xy * (-pos.z / t.z);
        reach *= min(1.0, 58.0/unit()/max(0.001, length(reach)));
        let dim = 1.0 - 0.07*min(1.0, g.glass.x*8.0);
        return readLight(paperUv(pos.xy + reach), lod) * dim;
    }
    return room(t, eye, ground);
}

fn lampLobe(t: vec3f, lamp: vec3f) -> f32 { return smoothstep(0.86, 0.985, dot(t, lamp)); }

// Follows one ray through the stone. With camera set it returns what the eye
// sees; otherwise how much lamp light the ray carries back to the paper.
// Alpha is the chord through the solid, zero when the ray misses.
fn trace(o: vec3f, d: vec3f, camera: bool, bounces: i32, eye: vec3f, ground: vec3f, lamp: vec3f) -> vec4f {
    let round = g.shape.z > 0.5;
    let off = o - (culet() + g.up.xyz*27.0);
    let along = dot(off, d);
    let bound = select(g.shape.x/g.shape.y*56.0 + 20.0, 72.0, round);
    if (dot(off, off) - along*along > bound*bound) { return vec4f(0.0); }
    let first = hull(o, d);
    if (first.tin >= first.tout || first.tout <= 0.0) { return vec4f(0.0); }
    let chord = first.tout - first.tin;
    if (bounces == 0) { return vec4f(first.tin, 0.0, 0.0, chord); }

    let ior = 1.0 + g.glass.x;
    let base = (ior - 1.0)/(ior + 1.0);
    let f0 = base*base;
    let split = g.glass.y * 0.085 * g.glass.x;
    var pos = o + d*first.tin;
    let mirror = fresnel(dot(-d, first.nin), select(f0, max(f0, 0.022), camera));
    var color = vec3f(0.0);
    if (camera) {
        color = mirror * room(reflect(d, first.nin), eye, ground);
    } else {
        color = vec3f(mirror * lampLobe(reflect(d, first.nin), lamp));
    }
    var dir = refract(d, first.nin, 1.0/ior);
    var through = vec3f(1.0 - mirror);
    let sigma = g.dye.xyz * unit();
    for (var i = 0; i < bounces; i++) {
        let wall = hull(pos, dir);
        let run = max(wall.tout, 0.0);
        pos += dir*run;
        through *= exp(-sigma*run);
        let c = dot(dir, wall.nout);
        let k = 1.0 - ior*ior*(1.0 - c*c);
        if (k > 0.0) {
            let inside = fresnel(sqrt(k), f0);
            let red = bend(dir, wall.nout, c, ior - split);
            let green = bend(dir, wall.nout, c, ior);
            let blue = bend(dir, wall.nout, c, ior + split);
            var leaving: vec3f;
            if (camera) {
                let lod = min(2.0, f32(i)*0.9);
                leaving = vec3f(seen(pos, red, lod, eye, ground).r, seen(pos, green, lod, eye, ground).g,
                    seen(pos, blue, lod, eye, ground).b);
            } else {
                leaving = vec3f(lampLobe(red, lamp), lampLobe(green, lamp), lampLobe(blue, lamp));
            }
            color += through * (1.0 - inside) * leaving;
            through *= inside;
        }
        dir = reflect(dir, wall.nout);
        if (max(through.x, max(through.y, through.z)) < 0.02) { break; }
    }
    // Light still caught inside leaves somewhere farther on, well mixed by then.
    if (camera) { color += through * exp(-sigma*40.0) * seen(pos, dir, 3.0, eye, ground) * 0.7; }
    return vec4f(color, chord);
}

fn outputColor(c: vec3f, p: vec2f) -> vec4f {
    // Highlights roll off above the paper's own range. Everything below is linear.
    let peak = max(c.x, max(c.y, c.z));
    let rolled = c * (min(peak, 0.82 + 0.18*(1.0 - exp(-(max(peak, 0.82) - 0.82)/0.18))) / max(peak, 0.0001));
    let noise = fract(52.982 * fract(dot(floor(p*g.shape.w), vec2f(0.06711, 0.00584)))) - 0.5;
    return vec4f(pow(max(rolled, vec3f(0.0)), vec3f(1.0/2.2)) + noise/255.0, 1.0);
}

@fragment fn fs_main(@location(0) uv: vec2f) -> @location(0) vec4f {
    let base = textureSampleLevel(page, linearSampler, uv, 0.0);
    let p = uv*g.center.z - g.center.xy;
    let axes = mat2x2f(g.axes.xy, g.axes.zw);
    let inv = mat2x2f(g.axes.w, -g.axes.y, -g.axes.z, g.axes.x) * (1.0/determinant(axes));
    let scale = unit();
    let q = (inv*p)/scale;
    let ray = normalize(vec3f(inv*g.rise.xy, -1.0));
    let eye = -ray;
    let lamp = g.light.xyz;
    let bounces = i32(g.view.y);

    // What reaches this point of the paper from the lamp. The lamp has some
    // breadth, so the shadow is taken from five rays across it.
    let origin = vec3f(q, -g.glass.w/scale);
    let glints = g.view.z > 0.5;
    var shade = vec3f(1.0);
    var veiled = false;
    let fall = trace(origin, lamp, false, select(0, bounces, glints), eye, vec3f(0.0), lamp);
    let own = smoothstep(0.0, 30.0, fall.a);
    var dark = own;
    let acrossLamp = normalize(vec3f(-lamp.y, lamp.x, 0.0));
    var lean = (acrossLamp + cross(lamp, acrossLamp)) * 0.06;
    for (var i = 0; i < 4; i++) {
        dark += smoothstep(0.0, 30.0, trace(origin, normalize(lamp + lean), false, 0, eye, vec3f(0.0), lamp).a);
        lean = cross(lamp, lean);
    }
    let solid = min(1.0, g.glass.x*8.0 + g.dye.w);
    if (dark > 0.0) {
        veiled = true;
        // What the stone lets through fades in with its own thickness on the middle ray.
        shade = mix(vec3f(1.0), 0.44 + 0.5*own*select(vec3f(0.0), fall.rgb, glints), dark*0.2*solid);
    }
    // Close under the stone the paper sees almost none of the room.
    let roof = trace(origin, vec3f(0.0, 0.0, 1.0), false, 0, eye, vec3f(0.0), lamp);
    if (roof.a > 0.0) {
        veiled = true;
        shade *= 1.0 - 0.5*solid*(1.0 - smoothstep(0.0, 70.0, roof.x));
    }
    // Light the stone throws back onto the paper around it.
    let near = 1.0 - smoothstep(88.0, 128.0, length(q));
    if (glints && near > 0.0 && solid > 0.0 && dark > 0.0) {
        var glow = vec3f(0.0);
        for (var i = 0; i < 3; i++) {
            let aim = normalize(vec3f(0.0, 0.0, 8.0 + 15.0*f32(i)) - origin);
            glow += trace(origin, aim, false, bounces, eye, vec3f(0.0), lamp).rgb * (0.35 + aim.z);
        }
        // Only where the shadow falls: stray light is lost on lit paper.
        glow *= 0.34 * near * solid * dark*0.2;
        if (max(glow.x, max(glow.y, glow.z)) > 0.004) {
            veiled = true;
            shade += glow;
        }
    }

    let count = i32(g.view.x);
    var jitter = select(select(vec2f(0.0), vec2f(0.25), count == 2), vec2f(0.125, 0.375), count > 2);
    var sum = vec3f(0.0);
    var covered = 0.0;
    var ground = vec3f(0.0);
    for (var i = 0; i < count; i++) {
        let at = q + (inv*jitter)/(scale*g.shape.w);
        let start = vec3f(at, 0.0) - ray*400.0;
        if (i == 0) { ground = readLight(paperUv(vec2f(0.0)), 3.0); }
        let hit = trace(start, ray, true, bounces, eye, ground, lamp);
        if (hit.a > 0.0) {
            sum += hit.rgb;
            covered += 1.0;
        }
        jitter = select(-jitter, vec2f(-jitter.y, jitter.x), count > 2);
    }
    if (covered == 0.0 && !veiled) { return base; }
    let paper = pow(base.rgb, vec3f(2.2)) * shade;
    return outputColor((sum + (f32(count) - covered)*paper)/f32(count), p);
}
