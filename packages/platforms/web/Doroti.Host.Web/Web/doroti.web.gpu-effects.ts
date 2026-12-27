import { effectGl, effectGpu, registerEffectAllocation, accountEffectBytes, effectProgramReady } from "./doroti.web.texture-worker.js";

// A block's bytes go to the buffer as runs of source bytes. direct: the parameter bytes are the block as they are.
interface Block { index: number; slot: number; size: number; direct: boolean; runs: { source: number; destination: number; length: number }[]; scratch?: Uint8Array; }
interface Pipeline { program: WebGLProgram; vao: WebGLVertexArrayObject; blocks: Block[]; checked: boolean; }
// The textures, framebuffer and uniform buffers of one draw. They go back to a pool
// once the GPU has finished with them, so a steady animation creates none.
interface Effect { gl: WebGL2RenderingContext; table: GlTextureTable; input: WebGLTexture; output: WebGLTexture; handles: [number, number];
  framebuffer: WebGLFramebuffer; width: number; height: number; mipLevels: number; bytes: number;
  uniforms: ({ buffer: WebGLBuffer; size: number } | undefined)[]; checked: boolean; idleSince: number; }
interface GlTextureTable { textures: (WebGLTexture | null)[]; getNewId(table: (WebGLTexture | null)[]): number; }
const effects = new Map<number, Effect>();
const gpuEffects = new Map<number, number>();
const pipelines = new WeakMap<WebGL2RenderingContext, Map<string, Pipeline>>();
// What a program is built from. The managed side sends it once, not with every draw:
// the sources and reflection of one effect can be several hundred kilobytes.
interface EffectSource { vertex: string; fragment: string; entry: string; metadata: string; }
const sources = new Map<string, EffectSource>();
/** Keeps what executeEffect builds the program of this key from. */
export function registerEffect(key: string, vertex: string, fragment: string, entry: string, metadata: string): void {
  sources.delete(key);
  if (sources.size >= 64) sources.delete(sources.keys().next().value!);
  sources.set(key, { vertex, fragment, entry, metadata });
}
// Sets nobody is drawing with, by size. Only sets of the current context are kept.
const idleEffects = new Map<string, Effect[]>();
let idleEffectBytes = 0;
let idleEffectLimit = 128 * 1024 * 1024;
const idleEffectAgeMs = 2000;
const contextLimits = new WeakMap<WebGL2RenderingContext, number>();
/** Bytes of pooled effect textures that no draw is using. */
export function effectPoolBytes(): number { return idleEffectBytes; }
/** How many bytes of unused effect textures may wait for the next draw. */
export function configureEffectPool(limitBytes: number): void {
  if (!Number.isSafeInteger(limitBytes) || limitBytes < 0) throw new Error("Invalid effect pool limit.");
  idleEffectLimit = limitBytes; trimEffectPool(Infinity);
}
function destroyEffect(effect: Effect): void {
  const { gl, table } = effect;
  for (const handle of effect.handles) table.textures[handle] = null;
  gl.deleteTexture(effect.input); gl.deleteTexture(effect.output); gl.deleteFramebuffer(effect.framebuffer);
  for (const uniform of effect.uniforms) if (uniform) gl.deleteBuffer(uniform.buffer);
  effect.uniforms.length = 0;
}
/** Deletes pooled sets unused for longer than maxAgeMs (all of them at zero) and those over the byte limit, oldest first. */
export function trimEffectPool(maxAgeMs = 0): void {
  const now = performance.now();
  for (const [key, list] of idleEffects) {
    while (list.length && (list[0].gl.isContextLost() || now - list[0].idleSince >= maxAgeMs)) {
      const effect = list.shift()!; idleEffectBytes -= effect.bytes; destroyEffect(effect);
    }
    if (!list.length) idleEffects.delete(key);
  }
  while (idleEffectBytes > idleEffectLimit) {
    let oldest: [string, Effect[]] | undefined;
    for (const entry of idleEffects) if (!oldest || entry[1][0].idleSince < oldest[1][0].idleSince) oldest = entry;
    if (!oldest) break;
    const effect = oldest[1].shift()!; idleEffectBytes -= effect.bytes; destroyEffect(effect);
    if (!oldest[1].length) idleEffects.delete(oldest[0]);
  }
}
const poolKey = (width: number, height: number, mipLevels: number): string => `${width}x${height}x${mipLevels}`;
function recycleEffect(effect: Effect): void {
  if (effect.gl.isContextLost() || effect.bytes > idleEffectLimit) { destroyEffect(effect); return; }
  effect.idleSince = performance.now();
  const key = poolKey(effect.width, effect.height, effect.mipLevels);
  let list = idleEffects.get(key); if (!list) { list = []; idleEffects.set(key, list); }
  list.push(effect); idleEffectBytes += effect.bytes;
  trimEffectPool(idleEffectAgeMs);
}
// Programs that prepareEffect linked ahead of their first draw, which finishes them.
interface Linking { program: WebGLProgram; vertex: WebGLShader; fragment: WebGLShader; done: boolean; }
const linking = new WeakMap<WebGL2RenderingContext, Map<string, Linking>>();
// Prepared programs that no draw has tried yet, for diagnostics.
const undrawn = new Set<string>();
/** How many prepared effect programs no draw has tried yet. */
export function effectsAwaitingDraw(): number { return undrawn.size; }
// One sampler object per filter combination; it overrides the parameters Ganesh keeps on the texture.
const samplers = new WeakMap<WebGL2RenderingContext, Map<number, WebGLSampler>>();
function inputSampler(gl: WebGL2RenderingContext, linear: boolean, mipmapped: boolean): WebGLSampler {
  let cache = samplers.get(gl); if (!cache) { cache = new Map(); samplers.set(gl, cache); }
  const key = (linear ? 1 : 0) | (mipmapped ? 2 : 0);
  let sampler = cache.get(key);
  if (!sampler) {
    sampler = gl.createSampler(); if (!sampler) throw new Error("Effect sampler allocation failed.");
    gl.samplerParameteri(sampler, gl.TEXTURE_MAG_FILTER, linear ? gl.LINEAR : gl.NEAREST);
    gl.samplerParameteri(sampler, gl.TEXTURE_MIN_FILTER, mipmapped ? (linear ? gl.LINEAR_MIPMAP_LINEAR : gl.NEAREST_MIPMAP_LINEAR)
      : linear ? gl.LINEAR : gl.NEAREST);
    gl.samplerParameteri(sampler, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.samplerParameteri(sampler, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    cache.set(key, sampler);
  }
  return sampler;
}
export function releaseEffectPrograms(gl: WebGL2RenderingContext): void {
  undrawn.clear();
  trimEffectPool(0);
  const owned = samplers.get(gl);
  if (owned) { for (const sampler of owned.values()) gl.deleteSampler(sampler); samplers.delete(gl); }
  const started = linking.get(gl);
  if (started) {
    for (const job of started.values()) { gl.deleteShader(job.vertex); gl.deleteShader(job.fragment); gl.deleteProgram(job.program); }
    started.clear(); linking.delete(gl);
  }
  const cache = pipelines.get(gl); if (!cache) return;
  for (const pipeline of cache.values()) { gl.deleteProgram(pipeline.program); gl.deleteVertexArray(pipeline.vao); }
  cache.clear(); pipelines.delete(gl);
}

// Nothing here reads the context's state back to restore it afterwards. Asking WebGL
// for bindings, or for an error, waits for the GPU process: saving and restoring
// around the two calls of one draw cost several milliseconds a frame. The managed
// caller resets Skia's view of the context after each call instead, so Skia sets
// again whatever it uses. What Skia never sets is put back by hand.

export function allocateEffect(width: number, height: number, mipLevels = 1): { token: number; input: number; output: number } {
  const gpu = effectGpu();
  // WebGPU copies the capture into a separate mipmapped texture; WebGL2 adds the levels to the capture itself.
  const level = width * height * 4;
  const size = level * 2 + (mipLevels > 1 ? Math.ceil(level / 3) + (gpu ? level : 0) : 0);
  if (!Number.isSafeInteger(width) || !Number.isSafeInteger(height) || width < 1 || height < 1 ||
      !Number.isSafeInteger(mipLevels) || mipLevels < 1 || mipLevels > 1 + Math.floor(Math.log2(Math.max(width, height))) ||
      !Number.isSafeInteger(size))
    throw new Error("Invalid effect capture dimensions or mip levels.");
  if (gpu) {
    const allocation = gpu.allocateGpuEffect(width, height, mipLevels);
    let token = 0;
    try {
      token = registerEffectAllocation(size, allocation.output, () => { allocation.destroy(); gpuEffects.delete(token); });
      gpuEffects.set(token, allocation.input);
      return { token, input: allocation.input, output: allocation.output };
    } catch (error) { allocation.destroy(); throw error; }
  }
  const table = effectGl(); const gl = table.currentContext.GLctx;
  let maxSize = contextLimits.get(gl);
  if (maxSize === undefined) { maxSize = gl.getParameter(gl.MAX_TEXTURE_SIZE) as number; contextLimits.set(gl, maxSize); }
  if (gl.isContextLost() || width > maxSize || height > maxSize)
    throw new Error("GPU effect texture dimensions exceed context limits.");
  const key = poolKey(width, height, mipLevels);
  const waiting = idleEffects.get(key);
  let effect = waiting?.pop();
  if (effect) {
    idleEffectBytes -= effect.bytes; if (!waiting!.length) idleEffects.delete(key);
    if (effect.gl !== gl) { destroyEffect(effect); effect = undefined; }
  }
  effect ??= createEffect(gl, table, width, height, mipLevels, size);
  const lease = effect;
  let token = 0;
  try {
    token = registerEffectAllocation(size, lease.handles[1], () => { effects.delete(token); recycleEffect(lease); });
    effects.set(token, lease);
    return { token, input: lease.handles[0], output: lease.handles[1] };
  } catch (error) { recycleEffect(lease); throw error; }
}

function createEffect(gl: WebGL2RenderingContext, table: GlTextureTable, width: number, height: number, mipLevels: number, bytes: number): Effect {
  const textures: WebGLTexture[] = []; const handles: number[] = [];
  let framebuffer: WebGLFramebuffer | null = null;
  try {
    gl.activeTexture(gl.TEXTURE0);
    for (let index = 0; index < 2; index++) {
      const texture = gl.createTexture(); if (!texture) throw new Error("Effect texture allocation failed.");
      textures.push(texture); gl.bindTexture(gl.TEXTURE_2D, texture);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.texStorage2D(gl.TEXTURE_2D, index === 0 ? mipLevels : 1, gl.RGBA8, width, height);
      const error = gl.getError();
      if (error !== gl.NO_ERROR) throw new Error(`WebGL effect texture allocation failed (${width}x${height}, error ${error}).`);
      const handle = table.getNewId(table.textures); handles.push(handle);
      table.textures[handle] = texture; (texture as WebGLTexture & { name: number }).name = handle;
    }
    framebuffer = gl.createFramebuffer(); if (!framebuffer) throw new Error("Effect FBO allocation failed.");
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, framebuffer);
    gl.framebufferTexture2D(gl.DRAW_FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.TEXTURE_2D, textures[1], 0);
    if (gl.checkFramebufferStatus(gl.DRAW_FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE) throw new Error("Effect FBO is incomplete.");
    return { gl, table, input: textures[0], output: textures[1], handles: [handles[0], handles[1]], framebuffer, width, height, mipLevels,
      bytes, uniforms: [], checked: false, idleSince: 0 };
  } catch (error) {
    for (const handle of handles) table.textures[handle] = null;
    textures.forEach(texture => gl.deleteTexture(texture)); gl.deleteFramebuffer(framebuffer);
    throw error;
  } finally { gl.bindTexture(gl.TEXTURE_2D, null); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, null); }
}

// Compiling and linking only issue commands. Asking for a status waits for the
// compiler, so nothing here asks.
function link(gl: WebGL2RenderingContext, vertex: string, fragment: string): Linking {
  const vs = gl.createShader(gl.VERTEX_SHADER); const fs = gl.createShader(gl.FRAGMENT_SHADER); const program = gl.createProgram();
  if (!vs || !fs || !program) {
    gl.deleteShader(vs); gl.deleteShader(fs); gl.deleteProgram(program); throw new Error("Effect shader allocation failed.");
  }
  gl.shaderSource(vs, vertex); gl.compileShader(vs); gl.shaderSource(fs, fragment); gl.compileShader(fs);
  gl.attachShader(program, vs); gl.attachShader(program, fs); gl.linkProgram(program);
  return { program, vertex: vs, fragment: fs, done: false };
}

/**
 * Starts linking an effect program ahead of its first draw. Returns true when a draw
 * can use it at once; otherwise effectProgramReady(key) follows once it is linked.
 * Where the browser links in the background (KHR_parallel_shader_compile), nothing
 * waits for it. Elsewhere a later task waits, so the current frame is shown first.
 */
export function prepareEffect(key: string, vertex: string, fragment: string, entry: string): boolean {
  const gpu = effectGpu();
  if (gpu) {
    const ready = gpu.prepareGpuEffect(key, vertex, fragment, entry, effectProgramReady);
    if (!ready) undrawn.add(key);
    return ready;
  }
  const gl = effectGl().currentContext.GLctx;
  if (gl.isContextLost() || pipelines.get(gl)?.has(key)) return true;
  let started = linking.get(gl); if (!started) { started = new Map(); linking.set(gl, started); }
  const existing = started.get(key); if (existing) return existing.done;
  undrawn.add(key);
  const parallel = gl.getExtension("KHR_parallel_shader_compile");
  const job = link(gl, vertex, fragment); started.set(key, job);
  // Nothing promises that the completion query sends queued commands, and an app
  // waiting for this link may draw nothing more. Send it now. (Chrome starts it
  // as soon without the flush.)
  gl.flush();
  const poll = (): void => {
    if (started.get(key) !== job) return; // drawn, or released with its context
    if (!gl.isContextLost()) {
      if (parallel && !gl.getProgramParameter(job.program, parallel.COMPLETION_STATUS_KHR)) { setTimeout(poll, 16); return; }
      if (!parallel) gl.getProgramParameter(job.program, gl.LINK_STATUS);
    }
    job.done = true; effectProgramReady(key);
  };
  setTimeout(poll, parallel ? 16 : 0);
  return false;
}

/** Whether a draw of this program would have to wait for prepareEffect's link. */
export function effectPending(key: string): boolean {
  const gpu = effectGpu();
  if (gpu) return gpu.gpuEffectPending(key);
  const job = linking.get(effectGl().currentContext.GLctx)?.get(key);
  return !!job && !job.done;
}

// A program that did not build fails the same way every time. Building it again
// with every frame would compile and link it at 60 Hz for nothing.
const failures = new WeakMap<WebGL2RenderingContext, Map<string, Error>>();

function pipeline(gl: WebGL2RenderingContext, key: string, source: EffectSource | undefined): Pipeline {
  let cache = pipelines.get(gl); if (!cache) { cache = new Map(); pipelines.set(gl, cache); }
  const cached = cache.get(key); if (cached) return cached;
  const failed = failures.get(gl)?.get(key); if (failed) throw failed;
  if (!source) throw new Error("GPU effect program source is unavailable.");
  try { return build(gl, cache, key, source); }
  catch (error) {
    if (error instanceof Error && !gl.isContextLost()) {
      let known = failures.get(gl); if (!known) { known = new Map(); failures.set(gl, known); }
      if (known.size >= 64) known.delete(known.keys().next().value!);
      known.set(key, error);
    }
    throw error;
  }
}

function build(gl: WebGL2RenderingContext, cache: Map<string, Pipeline>, key: string, source: EffectSource): Pipeline {
  const { metadata } = source;
  const started = linking.get(gl);
  const job = started?.get(key) ?? link(gl, source.vertex, source.fragment); started?.delete(key);
  const { vertex: vs, fragment: fs } = job;
  let program: WebGLProgram | null = job.program; let vao: WebGLVertexArrayObject | null = null;
  try {
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
      for (const shader of [vs, fs])
        if (!gl.getShaderParameter(shader, gl.COMPILE_STATUS)) throw new Error(`WGSL variant compilation: ${gl.getShaderInfoLog(shader)}`);
      throw new Error(`WGSL variant link: ${gl.getProgramInfoLog(program)}`);
    }
    vao = gl.createVertexArray(); if (!vao) throw new Error("Effect pipeline allocation failed.");
    gl.useProgram(program);
    const bindings = JSON.parse(metadata) as { samplers: { name: string }[]; uniforms: { name: string; binding: { group: number; binding: number }; size: number; fields: { name: string; offset: number; scalar: string }[] }[] };
    for (const sampler of bindings.samplers) gl.uniform1i(gl.getUniformLocation(program, sampler.name), 0);
    const blocks: Pipeline["blocks"] = [];
    const maxBlockSize = gl.getParameter(gl.MAX_UNIFORM_BLOCK_SIZE) as number;
    const count = gl.getProgramParameter(program, gl.ACTIVE_UNIFORM_BLOCKS) as number;
    for (let index = 0; index < count; index++) {
      const indices = gl.getActiveUniformBlockParameter(program, index, gl.UNIFORM_BLOCK_ACTIVE_UNIFORM_INDICES) as number[];
      const members = Array.from(indices, uniform => gl.getActiveUniform(program!, uniform)!);
      const blockName = gl.getActiveUniformBlockName(program, index);
      const mapping = bindings.uniforms.find(uniform => uniform.name === blockName);
      if (!mapping) throw new Error(`WGSL uniform block has no reflection mapping: ${members.map(m => m.name).join(',')}; reflected=${bindings.uniforms.map(u => u.name).join(',')}`);
      const size = gl.getActiveUniformBlockParameter(program, index, gl.UNIFORM_BLOCK_DATA_SIZE) as number;
      if (size > maxBlockSize) throw new Error("GLSL uniform block exceeds context limits.");
      const slot = mapping.binding.group === 1 ? 1 : 0;
      const offsets = gl.getActiveUniforms(program, Array.from(indices), gl.UNIFORM_OFFSET) as number[];
      // A complete sequence of vec4<f32> has identical WGSL and std140 bytes.
      // Verify both layouts before bypassing GLSL's identifier rewriting.
      if (size === mapping.size && mapping.fields.length * 4 === size &&
          mapping.fields.every((field, i) => field.offset === i * 4 && field.scalar === "f32") &&
          members.length * 16 === size && members.every(m => m.type === gl.FLOAT_VEC4 && m.size === 1) &&
          Array.from(offsets).sort((a, b) => a - b).every((offset, i) => offset === i * 16)) {
        gl.uniformBlockBinding(program, index, slot);
        blocks.push({ index, slot, size, direct: true, runs: [] });
        continue;
      }
      // An effect can have thousands of fields, each looked up once for each component.
      const fields = new Map<string, { name: string; offset: number; scalar: string }>();
      for (const field of mapping.fields) if (!fields.has(field.name)) fields.set(field.name, field);
      const arrays = gl.getActiveUniforms(program, Array.from(indices), gl.UNIFORM_ARRAY_STRIDE) as number[];
      const matrices = gl.getActiveUniforms(program, Array.from(indices), gl.UNIFORM_MATRIX_STRIDE) as number[];
      const copies: { source: number; destination: number }[] = [];
      members.forEach((uniform, member) => {
        const shape = uniformShape(gl, uniform.type);
        const qualified = uniform.name.startsWith(mapping.name + '.') ? uniform.name.slice(mapping.name.length + 1) : uniform.name;
        const path = qualified.slice(qualified.indexOf('.') + 1);
        for (let element = 0; element < uniform.size; element++) {
          const memberPath = uniform.size > 1 ? path.replace(/\[0\](?!.*\[0\])/, `[${element}]`) : path;
          const name = 'p_' + memberPath.replace(/\[(\d+)\]/g, '_$1').replace(/\./g, '_');
          const plain = 'p_' + memberPath.replace(/(\d)_(?=\.|\[|$)/g, '$1').replace(/\[(\d+)\]/g, '_$1').replace(/\./g, '_');
          for (let column = 0; column < shape.columns; column++) for (let row = 0; row < shape.rows; row++) {
            const fieldName = name + (shape.columns > 1 ? `_${column}_${row}` : shape.rows > 1 ? `_${row}` : '');
            // The GLSL writer appends an underscore to a member name that ends in a digit.
            const field = fields.get(fieldName) ?? fields.get(plain + fieldName.slice(name.length));
            if (!field) throw new Error(`WGSL field mapping unavailable for ${uniform.name}: ${fieldName}`);
            const destination = offsets[member] + element * arrays[member] + (shape.columns > 1 ? column * matrices[member] : 0) + row * 4;
            if (field.offset + 4 > mapping.size || destination + 4 > size) throw new Error("Invalid reflected uniform byte range.");
            copies.push({ source: field.offset, destination });
          }
        }
      });
      // Neighbouring components mostly lie side by side in both layouts: copy them as one run.
      copies.sort((a, b) => a.destination - b.destination);
      const runs: Block["runs"] = [];
      for (const copy of copies) {
        const last = runs[runs.length - 1];
        if (last && last.source + last.length === copy.source && last.destination + last.length === copy.destination) last.length += 4;
        else runs.push({ source: copy.source, destination: copy.destination, length: 4 });
      }
      const direct = runs.length === 1 && runs[0].source === 0 && runs[0].destination === 0 && runs[0].length === size;
      gl.uniformBlockBinding(program, index, slot); blocks.push({ index, slot, size, direct, runs });
    }
    const result: Pipeline = { program, vao, blocks, checked: false };
    if (cache.size >= 64) {
      const oldest = cache.entries().next().value!;
      gl.deleteProgram(oldest[1].program); gl.deleteVertexArray(oldest[1].vao); cache.delete(oldest[0]);
    }
    cache.set(key, result); program = null; vao = null;
    return result;
  } finally { gl.deleteShader(vs); gl.deleteShader(fs); gl.deleteProgram(program); gl.deleteVertexArray(vao); }
}

function uniformShape(gl: WebGL2RenderingContext, type: number): { columns: number; rows: number } {
  const shapes = new Map<number, [number, number]>([
    [gl.FLOAT, [1, 1]], [gl.INT, [1, 1]], [gl.UNSIGNED_INT, [1, 1]],
    [gl.FLOAT_VEC2, [1, 2]], [gl.INT_VEC2, [1, 2]], [gl.UNSIGNED_INT_VEC2, [1, 2]],
    [gl.FLOAT_VEC3, [1, 3]], [gl.INT_VEC3, [1, 3]], [gl.UNSIGNED_INT_VEC3, [1, 3]],
    [gl.FLOAT_VEC4, [1, 4]], [gl.INT_VEC4, [1, 4]], [gl.UNSIGNED_INT_VEC4, [1, 4]],
    [gl.FLOAT_MAT2, [2, 2]], [gl.FLOAT_MAT3, [3, 3]], [gl.FLOAT_MAT4, [4, 4]],
    [gl.FLOAT_MAT2x3, [2, 3]], [gl.FLOAT_MAT2x4, [2, 4]], [gl.FLOAT_MAT3x2, [3, 2]],
    [gl.FLOAT_MAT3x4, [3, 4]], [gl.FLOAT_MAT4x2, [4, 2]], [gl.FLOAT_MAT4x3, [4, 3]],
  ]);
  const shape = shapes.get(type); if (!shape) throw new Error(`Unsupported GLSL uniform type ${type}.`);
  return { columns: shape[0], rows: shape[1] };
}

const frameBytes = new Uint8Array(32);
const frameData = new DataView(frameBytes.buffer);

/**
 * Draws the effect into its output texture. parameters is the managed side's view of
 * the uniform bytes, valid only during the call. Returns false when this owner has
 * neither the program nor what it is built from: send registerEffect and call again.
 */
export function executeEffect(token: number, key: string, parameters: { slice(): Uint8Array }, time = 0, deltaTime = 0, logicalWidth = 0, logicalHeight = 0, linear = false): boolean {
  const gpu = effectGpu();
  const source = sources.get(key);
  if (gpu) {
    const handle = gpuEffects.get(token); if (!handle) throw new Error("Stale WebGPU effect lease.");
    if (!source && !gpu.gpuEffectBuilt(key)) return false;
    undrawn.delete(key);
    const bytes = parameters.slice();
    accountEffectBytes(token, 32 + Math.max(16, Math.ceil(bytes.length / 16) * 16));
    gpu.executeGpuEffect(handle, key, source?.vertex ?? "", source?.fragment ?? "", source?.entry ?? "", bytes, time, deltaTime, logicalWidth, logicalHeight, linear);
    return true;
  }
  const effect = effects.get(token); if (!effect) throw new Error("Stale GPU effect texture lease.");
  const gl = effectGl().currentContext.GLctx;
  if (effect.gl !== gl || gl.isContextLost()) throw new Error("GPU effect context generation changed.");
  if (!source && !pipelines.get(gl)?.has(key) && !failures.get(gl)?.has(key)) return false;
  undrawn.delete(key);
  // A copy outside the WebAssembly heap, which is shared memory in a threaded runtime.
  const bytes = parameters.slice();
  try {
    const pass = pipeline(gl, key, source);
    gl.useProgram(pass.program); gl.bindVertexArray(pass.vao);
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, effect.framebuffer);
    gl.viewport(0, 0, effect.width, effect.height); gl.colorMask(true, true, true, true);
    gl.disable(gl.BLEND); gl.disable(gl.DEPTH_TEST); gl.disable(gl.STENCIL_TEST); gl.disable(gl.SCISSOR_TEST); gl.disable(gl.CULL_FACE);
    gl.disable(gl.RASTERIZER_DISCARD); gl.disable(gl.SAMPLE_ALPHA_TO_COVERAGE); gl.disable(gl.SAMPLE_COVERAGE);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, effect.input);
    if (effect.mipLevels > 1) {
      // Skia has flushed level 0. It wrapped the texture as single-level, so reopen the whole chain first.
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_BASE_LEVEL, 0);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAX_LEVEL, effect.mipLevels - 1);
      gl.generateMipmap(gl.TEXTURE_2D);
    }
    gl.bindSampler(0, inputSampler(gl, linear, effect.mipLevels > 1));
    frameData.setUint32(0, effect.width, true); frameData.setUint32(4, effect.height, true);
    frameData.setUint32(8, effect.width, true); frameData.setUint32(12, effect.height, true);
    frameData.setFloat32(16, logicalWidth || effect.width, true); frameData.setFloat32(20, logicalHeight || effect.height, true);
    frameData.setFloat32(24, time, true); frameData.setFloat32(28, deltaTime, true);
    for (const block of pass.blocks) {
      const input = block.slot === 0 ? frameBytes : bytes;
      let data: Uint8Array;
      if (block.direct) {
        if (input.length < block.size) throw new Error("GPU effect uniform bytes are incomplete.");
        data = input.length === block.size ? input : input.subarray(0, block.size);
      } else {
        // The gaps between the runs are padding and stay zero.
        data = block.scratch ??= new Uint8Array(block.size);
        for (const run of block.runs) {
          if (run.source + run.length > input.length) throw new Error("GPU effect uniform bytes are incomplete.");
          data.set(input.subarray(run.source, run.source + run.length), run.destination);
        }
      }
      accountEffectBytes(token, block.size);
      // The set's own buffer: the GPU finished with its last contents before the set came back to the pool.
      let uniform = effect.uniforms[block.slot];
      if (uniform?.size === block.size) {
        gl.bindBuffer(gl.UNIFORM_BUFFER, uniform.buffer); gl.bufferSubData(gl.UNIFORM_BUFFER, 0, data);
      } else {
        if (uniform) { gl.deleteBuffer(uniform.buffer); effect.uniforms[block.slot] = undefined; }
        const buffer = gl.createBuffer(); if (!buffer) throw new Error("Effect uniform buffer allocation failed.");
        uniform = effect.uniforms[block.slot] = { buffer, size: block.size };
        gl.bindBuffer(gl.UNIFORM_BUFFER, buffer); gl.bufferData(gl.UNIFORM_BUFFER, data, gl.DYNAMIC_DRAW);
      }
      gl.bindBufferBase(gl.UNIFORM_BUFFER, block.slot, uniform.buffer);
    }
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    // Asking for an error waits for the GPU process. Ask while the program or the
    // textures are new, which is when a draw can start to fail; not with every frame.
    if (!pass.checked || !effect.checked) {
      const error = gl.getError(); if (error !== gl.NO_ERROR) throw new Error(`WebGL GPU effect error ${error}.`);
      pass.checked = effect.checked = true;
    }
    return true;
  } finally {
    // Skia binds its own program, buffers, textures and framebuffer again after the
    // caller's reset. It knows nothing of uniform buffer bindings, and a sampler left
    // on unit 0 would override the filtering of whatever texture Skia binds there.
    if (!gl.isContextLost()) {
      gl.bindSampler(0, null); gl.bindTexture(gl.TEXTURE_2D, null);
      gl.bindBufferBase(gl.UNIFORM_BUFFER, 0, null); gl.bindBufferBase(gl.UNIFORM_BUFFER, 1, null);
      gl.bindBuffer(gl.UNIFORM_BUFFER, null);
      gl.bindVertexArray(null); gl.useProgram(null); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, null);
    }
  }
}
