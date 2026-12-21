@group(0) @binding(0) var page: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;

// The stone is a convex solid lying on the paper however it came to rest.
// Rays are followed in book space, x and y on the page and z above it, from
// the point of the paper under the stone's centre of mass. Lengths use the
// cut's design units: a step cut is 112 units wide, a brilliant 128 and a
// cabochon 128 long. The uncut crystals are 112 and 92 from point to point.
struct Optics {
    center: vec4f,  // capture-local point of the paper under the stone, capture side, unused
    axes: vec4f,    // screen offsets of the book's x and y unit vectors there
    rise: vec4f,    // screen offset of one unit of height
    shape: vec4f,   // half sizes, cut (step, brilliant, cabochon, prism, octahedron), pixel ratio
    glass: vec4f,   // index above one, dispersion, colour split, drop of the far surface
    dye: vec4f,     // absorption per logical pixel, coloured stone
    light: vec4f,   // unit vector towards the lamp in book space, intensity
    view: vec4f,    // rays per pixel, internal bounces, caustic rays, extra shadow rays
    right: vec4f,   // the cut's own x axis in book space, and x of its culet
    ahead: vec4f,   // its y axis, and y of the culet
    up: vec4f,      // its z axis, from culet to table, and the culet's height
    body: vec4f,    // milk scattered per logical pixel, play of colour, sheen
    studio: vec4f,  // cosine and sine of the turn that brings the studio's main light over the lamp, exposure, in use
    env: array<vec4u, 952>,  // the studio above the book, STUDIO texels packed as RGB9E5, four to an element
}
// The studio map's width and height in texels, and the texels per radian down from the zenith.
// BakeStudio in the project file makes the map; these repeat its size.
const STUDIO = vec2i(112, 34);
const STUDIO_ROWS = 19.098593;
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
    s = cut(s, vec3f(m*0.68016, 0.73306), 82.476, o, d);
    s = cut(s, vec3f(m*0.64038, -0.76805), 1.626, o, d);
    return s;
}

fn unit() -> f32 { return select(g.shape.y/56.0, g.shape.x/64.0, g.shape.z > 0.5); }

fn culet() -> vec3f { return vec3f(g.right.w, g.ahead.w, g.up.w) / unit(); }
fn inward(v: vec3f) -> vec3f { return vec3f(dot(g.right.xyz, v), dot(g.ahead.xyz, v), dot(g.up.xyz, v)); }
fn outward(v: vec3f) -> vec3f { return g.right.xyz*v.x + g.ahead.xyz*v.y + g.up.xyz*v.z; }

// The dome of a cabochon: the upper half of an ellipsoid 32 high.
fn dome(a: Span, o: vec3f, d: vec3f) -> Span {
    var s = a;
    let size = vec3f(64.0, g.shape.y/unit(), 32.0);
    // Measured from where the ray passes the middle most closely, to keep the roots exact.
    let shift = -dot(o, d);
    let p = (o + d*shift)/size;
    let v = d/size;
    let vv = dot(v, v);
    let pv = dot(p, v);
    let disc = pv*pv - vv*(dot(p, p) - 1.0);
    if (disc <= 0.0) {
        s.tin = 1000000.0;
        return s;
    }
    let root = sqrt(disc);
    let enter = shift + (-pv - root)/vv;
    let leave = shift + (-pv + root)/vv;
    if (enter > s.tin) { s.tin = enter; s.nin = normalize((o + d*enter)/(size*size)); }
    if (leave < s.tout) { s.tout = leave; s.nout = normalize((o + d*leave)/(size*size)); }
    return s;
}

// Where a ray in book space enters and leaves the stone. The facets are cut
// in the stone's own axes, z rising from the culet to the table.
fn hull(start: vec3f, along: vec3f) -> Span {
    let o = inward(start - culet());
    let d = inward(along);
    var s = Span(-1000000.0, 1000000.0, vec3f(0.0, 0.0, 1.0), vec3f(0.0, 0.0, 1.0));
    s = cut(s, vec3f(0.0, 0.0, -1.0), 0.0, o, d);
    if (g.shape.z > 3.5) {
        // An octahedron stood on one point.
        var m = vec2f(1.0, 1.0);
        for (var k = 0; k < 4; k++) {
            s = cut(s, vec3f(m, 1.0)*0.57735, 53.116, o, d);
            s = cut(s, vec3f(m, -1.0)*0.57735, 0.0, o, d);
            m = vec2f(-m.y, m.x);
        }
    } else if (g.shape.z > 2.5) {
        // A quartz crystal: six sides, and at each end three large and three
        // small faces that close it to a point.
        var m = vec2f(1.0, 0.0);
        for (var k = 0; k < 6; k++) {
            let small = f32(k % 2);
            s = cut(s, vec3f(m, 0.0), 22.5, o, d);
            s = cut(s, vec3f(m*0.7859, 0.6184), 69.26 + 4.33*small, o, d);
            s = cut(s, vec3f(m*0.7859, -0.6184), 4.33*(1.0 - small), o, d);
            m = turn(m, 0.5, 0.86603);
        }
    } else if (g.shape.z > 1.5) {
        s = dome(s, o, d);
    } else if (g.shape.z > 0.5) {
        s = cut(s, vec3f(0.0, 0.0, 1.0), 74.52, o, d);
        var m = vec2f(1.0, 0.0);
        for (var k = 0; k < 8; k++) {
            s = cut(s, vec3f(m*0.59296, 0.80523), 81.649, o, d);
            s = cut(s, vec3f(m*0.62542, -0.78029), 0.842, o, d);
            s = cut(s, vec3f(turn(m, 0.92388, 0.38268)*0.38152, 0.92436), 81.749, o, d);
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

// A sphere that holds the stone: how far above the culet its middle is, and how wide it is.
fn girth() -> vec2f {
    if (g.shape.z > 3.5) { return vec2f(46.0, 48.0); }
    if (g.shape.z > 2.5) { return vec2f(56.0, 58.0); }
    if (g.shape.z > 1.5) { return vec2f(27.0, 72.0); }
    if (g.shape.z > 0.5) { return vec2f(37.0, 72.0); }
    return vec2f(27.0, g.shape.x/g.shape.y*56.0 + 20.0);
}

fn readLight(uv: vec2f, lod: f32) -> vec3f {
    let c = textureSampleLevel(page, linearSampler, uv, lod).rgb;
    return pow(c, vec3f(2.2));
}

fn studioTexel(x: i32, y: i32) -> vec3f {
    let i = y*STUDIO.x + x;
    // Picked with select: WebGL emulates a vector indexed at run time, slowly.
    let e = g.env[i/4];
    let r = i%4;
    let w = select(select(e.x, e.y, r == 1), select(e.z, e.w, r == 3), r >= 2);
    return vec3f(vec3u(w, w >> 9u, w >> 18u) & vec3u(511u)) * exp2(f32(w >> 27u) - 24.0);
}

// The photographed studio in the direction d. It turns about the book's
// upright axis, so most of its light always comes from where the lamp stands.
fn studio(d: vec3f) -> vec3f {
    let t = vec2f(d.x*g.studio.x + d.y*g.studio.y, d.y*g.studio.x - d.x*g.studio.y);
    let u = (atan2(t.y, t.x)*0.15915494 + 0.5)*f32(STUDIO.x) - 0.5;
    let v = clamp(acos(clamp(d.z, -1.0, 1.0))*STUDIO_ROWS - 0.5, 0.0, f32(STUDIO.y - 1));
    let x0 = (i32(floor(u)) + STUDIO.x) % STUDIO.x;
    let x1 = (x0 + 1) % STUDIO.x;
    let y0 = i32(floor(v));
    let y1 = min(y0 + 1, STUDIO.y - 1);
    let f = vec2f(u, v) - floor(vec2f(u, v));
    return mix(mix(studioTexel(x0, y0), studioTexel(x1, y0), f.x),
        mix(studioTexel(x0, y1), studioTexel(x1, y1), f.x), f.y) * g.studio.z;
}

// What the stone sees around it: the studio, or else a dim room with one warm
// lamp and a cool window opposite. Either way the reader's own shade falls on it.
fn room(d: vec3f, eye: vec3f, ground: vec3f) -> vec3f {
    if (g.studio.w > 0.5) {
        let s = studio(d) * (1.0 - 0.85*smoothstep(0.90, 0.985, dot(d, eye))) * g.light.w;
        return mix(s, ground*0.62, smoothstep(0.02, -0.16, d.z));
    }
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

// What light leaving the stone at pos along t comes from: the paper below,
// where paper is set, or else the room.
fn seen(pos: vec3f, t: vec3f, lod: f32, eye: vec3f, ground: vec3f, paper: bool) -> vec3f {
    if (paper && t.z < -0.02) {
        var reach = t.xy * (-pos.z / t.z);
        reach *= min(1.0, 58.0/unit()/max(0.001, length(reach)));
        let dim = 1.0 - 0.07*min(1.0, g.glass.x*8.0);
        return readLight(paperUv(pos.xy + reach), lod) * dim;
    }
    return room(t, eye, ground);
}

fn lampLobe(t: vec3f, lamp: vec3f) -> f32 { return smoothstep(0.86, 0.985, dot(t, lamp)); }

// Which way the lamp lies for something inside the stone, behind a point of its skin.
fn sunk(lamp: vec3f, n: vec3f, ior: f32) -> vec3f {
    let eta = 1.0/ior;
    let c = max(dot(lamp, n), 0.0);
    return normalize(eta*lamp + (sqrt(1.0 - eta*eta*(1.0 - c*c)) - eta*c)*n);
}

fn scatter(p: vec3f) -> vec3f {
    var q = fract(p * vec3f(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yxz + 33.33);
    return fract((q.xxy + q.yxx) * q.zyx);
}

// From red at zero through green and blue.
fn spectrum(h: f32) -> vec3f {
    return clamp(abs(fract(h + vec3f(0.0, 2.0/3.0, 1.0/3.0))*6.0 - 3.0) - 1.0, vec3f(0.0), vec3f(1.0));
}

// Opal's play of colour. Its body is grains of ordered spheres. Each grain
// mirrors one colour, set by its spacing and the angle it is seen at, and
// mirrors it only where its layers send the lamp towards the eye.
fn fire(start: vec3f, dir: vec3f, run: f32, within: vec3f, haze: vec3f) -> vec3f {
    let o = inward(start - culet());
    let d = inward(dir);
    let mid = normalize(inward(within) - d);
    var sum = vec3f(0.0);
    for (var s = 0; s < 3; s++) {
        let deep = 3.0 + 13.0*f32(s);
        if (deep > run) { break; }
        // Grains are not ruled off straight: their borders wander.
        let even = (o + d*deep) / vec3f(12.0, 12.0, 18.0);
        let p = even + 0.3*sin(even.yzx*2.3 + vec3f(0.0, 1.9, 3.7));
        let base = floor(p - 0.5);
        var best = 9.0;
        var next = 9.0;
        var grain = base;
        for (var k = 0; k < 8; k++) {
            let c = base + vec3f(f32(k % 2), f32((k / 2) % 2), f32(k / 4));
            let reach = c + 0.25 + 0.5*scatter(c) - p;
            let apart = dot(reach, reach);
            if (apart < best) {
                next = best;
                best = apart;
                grain = c;
            } else if (apart < next) {
                next = apart;
            }
        }
        let r = scatter(grain + 17.0);
        // The layers of a grain lie mostly across the stone's axis.
        let m = normalize(vec3f((scatter(grain + 41.0).xy - 0.5)*1.5, 1.0));
        let facing = abs(dot(d, m));
        let flash = smoothstep(0.72, 0.99, abs(dot(mid, m)));
        let lit = flash*flash + 0.07*smoothstep(0.45, 0.95, facing);
        // Wide spacing sends back red, and a slanting view shifts every grain towards blue.
        let wave = (0.76 + 0.34*r.x*r.x) * facing;
        let colour = spectrum(clamp((1.08 - wave)/0.44, 0.0, 1.0) * 0.76);
        let seam = smoothstep(0.0, 0.3, sqrt(next) - sqrt(best));
        sum += colour * lit * seam * exp(-haze*deep) * (0.55 + 0.45*r.y);
    }
    return sum;
}

// Follows one ray through the stone. With camera set it returns what the eye
// sees; otherwise how much lamp light the ray carries back to the paper.
// Alpha is the chord through the solid, zero when the ray misses.
// Shader compilers copy a function into every place that calls it, and the
// Direct3D compiler behind WebGL on Windows spends seconds on each copy of hull
// and room. So fs_main calls trace from one place, and trace calls hull and seen
// from one place each.
fn trace(o: vec3f, d: vec3f, camera: bool, bounces: i32, eye: vec3f, ground: vec3f, lamp: vec3f) -> vec4f {
    let ball = girth();
    let off = o - (culet() + g.up.xyz*ball.x);
    let along = dot(off, d);
    if (dot(off, off) - along*along > ball.y*ball.y) { return vec4f(0.0); }
    let ior = 1.0 + g.glass.x;
    let base = (ior - 1.0)/(ior + 1.0);
    let f0 = base*base;
    let split = g.glass.y * 0.085 * g.glass.x;
    let three = g.glass.z > 0.5;
    let sigma = g.dye.xyz * unit();
    // A cloudy body scatters blue the most: it glows bluish and lets a warmer light through.
    let haze = vec3f(0.62, 0.86, 1.30) * (g.body.x * unit());
    var pos = o;
    var dir = d;
    var chord = 0.0;
    var color = vec3f(0.0);
    var through = vec3f(1.0);
    var within = vec3f(0.0);
    var glow = vec3f(0.3);
    // Each pass follows the ray to a surface and lets out the light that leaves
    // there. The first finds where the ray goes in and what the skin mirrors. For
    // the eye one more pass after the bounces lets out the light still caught
    // inside, which leaves somewhere farther on, well mixed by then.
    let last = select(bounces - 1, bounces, camera);
    for (var i = -1; i <= last; i++) {
        var wall = Span(0.0, 0.0, vec3f(0.0), vec3f(0.0));
        if (i < bounces) { wall = hull(pos, dir); }
        let c = dot(dir, wall.nout);
        // How much leaves, and which way: along out, or bent through the wall.
        var share = vec3f(0.0);
        var out = dir;
        var bent = false;
        var lod = 3.0;
        var paper = true;
        if (i < 0) {
            if (wall.tin >= wall.tout || wall.tout <= 0.0) { return vec4f(0.0); }
            chord = wall.tout - wall.tin;
            if (bounces == 0) { return vec4f(wall.tin, 0.0, 0.0, chord); }
            pos = o + d*wall.tin;
            let mirror = fresnel(dot(-d, wall.nin), select(f0, max(f0, 0.022), camera));
            share = vec3f(mirror);
            out = reflect(d, wall.nin);
            // The skin mirrors the room.
            paper = false;
            if (camera) { glow = vec3f(0.80, 0.90, 1.0) * g.light.w * (0.18 + 0.56*pow(0.5 + 0.5*dot(wall.nin, lamp), 1.5)); }
            dir = refract(d, wall.nin, 1.0/ior);
            through = vec3f(1.0 - mirror);
            within = sunk(lamp, wall.nin, ior);
        } else if (i < bounces) {
            let run = max(wall.tout, 0.0);
            if (camera && i == 0) {
                if (g.body.y > 0.0) { color += through * g.body.y * 4.0 * g.light.w * fire(pos, dir, run, within, haze); }
                // Moonstone's layers lie across its axis and send back a broad blue glow.
                let layers = abs(dot(normalize(within - dir), g.up.xyz));
                color += through * g.body.z * g.light.w * vec3f(0.36, 0.63, 1.0) * 2.4 * pow(layers, 30.0) * (1.0 - exp(-run/20.0));
            }
            let clear = exp(-haze*run);
            color += through * (1.0 - clear) * glow;
            pos += dir*run;
            through *= clear * exp(-sigma*run);
            let k = 1.0 - ior*ior*(1.0 - c*c);
            if (k > 0.0) {
                let inside = fresnel(sqrt(k), f0);
                share = through * (1.0 - inside);
                bent = true;
                lod = max(min(2.0, f32(i)*0.9), min(3.0, 2.5*haze.y*run));
                through *= inside;
            }
        } else {
            let clear = exp(-haze*40.0);
            color += through * (1.0 - clear)*glow;
            share = through * clear * exp(-sigma*40.0) * 0.7;
        }
        if (i < 0 || bent || i == bounces) {
            // Red, green and blue are bent by their own amounts. Without the split
            // all three leave together, along green's way.
            let each = bent && three;
            var leaving = vec3f(0.0);
            for (var h = select(1, 0, each); h < select(2, 3, each); h++) {
                var to = out;
                if (bent) { to = bend(dir, wall.nout, c, ior + split*f32(h - 1)); }
                var light = vec3f(0.0);
                if (camera) {
                    light = seen(pos, to, lod, eye, ground, paper);
                } else {
                    light = vec3f(lampLobe(to, lamp));
                }
                leaving += light * select(vec3f(1.0), vec3f(f32(h == 0), f32(h == 1), f32(h == 2)), each);
            }
            color += share * leaving;
        }
        if (i >= 0 && i < bounces) {
            dir = reflect(dir, wall.nout);
            // So little is left that the rest goes straight to the last pass.
            if (max(through.x, max(through.y, through.z)) < 0.02) { i = bounces - 1; }
        }
    }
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

    let count = i32(g.view.x);
    var jitter = select(select(vec2f(0.0), vec2f(0.25), count == 2), vec2f(0.125, 0.375), count > 2);
    var sum = vec3f(0.0);
    var covered = 0.0;
    let ground = readLight(paperUv(vec2f(0.0)), 3.0);

    // What reaches this point of the paper from the lamp. The lamp has some
    // breadth, so a soft shadow is taken from more rays across it.
    let origin = vec3f(q, -g.glass.w/scale);
    let glints = g.view.z > 0.5;
    let solid = min(1.0, g.glass.x*8.0 + g.dye.w);
    let near = 1.0 - smoothstep(88.0, 128.0, length(q));
    let acrossLamp = normalize(vec3f(-lamp.y, lamp.x, 0.0));
    var lean = (acrossLamp + cross(lamp, acrossLamp)) * 0.06;
    // The extra rays stand evenly round the lamp. Each pixel turns the ring by its own
    // angle and draws it in a little, so the edge of the shadow shades off in a fine
    // grain and not in as many steps as there are rays.
    let around = i32(g.view.w);
    let spin = 6.2831853/max(f32(around), 1.0);
    let cell = floor(uv*g.center.z*g.shape.w);
    let grain = fract(52.9829189 * fract(dot(cell, vec2f(0.06711056, 0.00583715))));
    let turned = grain*spin;
    let drawn = fract(52.9829189 * fract(dot(cell.yx + 47.0, vec2f(0.06711056, 0.00583715))));
    lean = (lean*cos(turned) + cross(lamp, lean)*sin(turned)) * sqrt(0.3 + 0.7*drawn);
    // Light the stone throws back onto the paper around it.
    let rays = select(0, i32(g.view.z), glints && near > 0.0 && solid > 0.0);

    // Every ray in turn, the eye's first. From the paper (i from zero) one goes
    // straight up, one to the middle of the lamp, the extra ones round the lamp,
    // and last those thrown back, aimed at points over the stone from just above
    // the paper upwards.
    var roof = vec4f(0.0);
    var fall = vec4f(0.0);
    var dark = 0.0;
    var glow = vec3f(0.0);
    for (var n = 0; n < count + 2 + around + rays; n++) {
        let i = n - count;
        var source = origin;
        var aim = lamp;
        var depth = 0;
        if (i < 0) {
            source = vec3f(q + (inv*jitter)/(scale*g.shape.w), 0.0) - ray*400.0;
            aim = ray;
            depth = bounces;
        } else if (i == 0) {
            // Where every ray meets the stone the paper under it is out of sight, and so is its shadow.
            if (covered == f32(count)) { break; }
            aim = vec3f(0.0, 0.0, 1.0);
        } else if (i == 1) {
            depth = select(0, bounces, glints);
        } else if (i < 2 + around) {
            aim = normalize(lamp + lean);
            lean = lean*cos(spin) + cross(lamp, lean)*sin(spin);
        } else {
            // Only where the shadow falls: stray light is lost on lit paper.
            if (dark <= 0.0) { break; }
            let up = select(0.5, f32(i - 2 - around)/max(f32(rays - 1), 1.0), rays > 1);
            aim = normalize(vec3f(0.0, 0.0, 8.0 + 30.0*up) - origin);
            depth = bounces;
        }
        let hit = trace(source, aim, i < 0, depth, eye, ground, lamp);
        if (i < 0) {
            if (hit.a > 0.0) {
                sum += hit.rgb;
                covered += 1.0;
            }
            jitter = select(-jitter, vec2f(-jitter.y, jitter.x), count > 2);
        } else if (i == 0) {
            roof = hit;
        } else if (i == 1) {
            fall = hit;
            dark = smoothstep(0.0, 30.0, hit.a);
        } else if (i < 2 + around) {
            dark += smoothstep(0.0, 30.0, hit.a);
        } else {
            glow += hit.rgb * (0.35 + aim.z);
        }
    }
    if (covered == f32(count)) { return outputColor(sum/covered, p); }

    // Coverage of the lamp, from none to whole.
    dark /= 1.0 + f32(around);
    var shade = vec3f(1.0);
    var veiled = false;
    if (dark > 0.0) {
        veiled = true;
        // What the stone lets through fades in with its own thickness on the middle ray.
        let own = smoothstep(0.0, 30.0, fall.a);
        shade = mix(vec3f(1.0), 0.44 + 0.5*own*select(vec3f(0.0), fall.rgb, glints), dark*solid);
    }
    // Close under the stone the paper sees almost none of the room.
    if (roof.a > 0.0) {
        veiled = true;
        shade *= 1.0 - 0.5*solid*(1.0 - smoothstep(0.0, 70.0, roof.x));
    }
    if (rays > 0 && dark > 0.0) {
        glow *= 1.02/f32(rays) * near * solid * dark;
        if (max(glow.x, max(glow.y, glow.z)) > 0.004) {
            veiled = true;
            shade += glow;
        }
    }

    if (covered == 0.0 && !veiled) { return base; }
    let paper = pow(base.rgb, vec3f(2.2)) * shade;
    return outputColor((sum + (f32(count) - covered)*paper)/f32(count), p);
}
