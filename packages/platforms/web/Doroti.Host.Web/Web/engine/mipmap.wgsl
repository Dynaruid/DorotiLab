// One level of an effect's mipmapped input: a linear 2:1 copy of the level above.
// The Web host's WebGPU effect executor is the only user (doroti.webgpu.ts). The build
// places this text in doroti.web.engine-shaders.js; nothing is fetched while drawing.
@group(0) @binding(0) var source: texture_2d<f32>;
@group(0) @binding(1) var linearSampler: sampler;
struct Vertex { @builtin(position) position: vec4f, @location(0) uv: vec2f }
@vertex fn vs(@builtin(vertex_index) index: u32) -> Vertex {
  let uv = vec2f(f32((index << 1u) & 2u), f32(index & 2u));
  return Vertex(vec4f(uv * vec2f(2.0, -2.0) + vec2f(-1.0, 1.0), 0.0, 1.0), uv);
}
@fragment fn fs(@location(0) uv: vec2f) -> @location(0) vec4f { return textureSampleLevel(source, linearSampler, uv, 0.0); }
