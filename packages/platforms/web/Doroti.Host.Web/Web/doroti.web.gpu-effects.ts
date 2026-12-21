import { effectGl, effectGpu, registerEffectAllocation, accountEffectBytes, effectProgramReady } from "./doroti.web.texture-worker.js";

interface Pipeline { program: WebGLProgram; vao: WebGLVertexArrayObject; blocks: { index: number; slot: number; size: number; copies: { source: number; destination: number }[] }[]; }
interface Effect { gl: WebGL2RenderingContext; input: WebGLTexture; output: WebGLTexture; framebuffer: WebGLFramebuffer; width: number; height: number; mipLevels: number; buffers: WebGLBuffer[]; }
const effects = new Map<number, Effect>();
const gpuEffects = new Map<number, number>();
const pipelines = new WeakMap<WebGL2RenderingContext, Map<string, Pipeline>>();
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

function state<T>(gl: WebGL2RenderingContext, action: () => T): T {
  const program = gl.getParameter(gl.CURRENT_PROGRAM) as WebGLProgram | null;
  const draw = gl.getParameter(gl.DRAW_FRAMEBUFFER_BINDING) as WebGLFramebuffer | null;
  const read = gl.getParameter(gl.READ_FRAMEBUFFER_BINDING) as WebGLFramebuffer | null;
  const vao = gl.getParameter(gl.VERTEX_ARRAY_BINDING) as WebGLVertexArrayObject | null;
  const active = gl.getParameter(gl.ACTIVE_TEXTURE) as number;
  const viewport = gl.getParameter(gl.VIEWPORT) as Int32Array;
  const scissor = gl.getParameter(gl.SCISSOR_BOX) as Int32Array;
  const mask = gl.getParameter(gl.COLOR_WRITEMASK) as boolean[];
  const uniform = gl.getParameter(gl.UNIFORM_BUFFER_BINDING) as WebGLBuffer | null;
  const bindings = [0, 1].map(index => ({
    buffer: gl.getIndexedParameter(gl.UNIFORM_BUFFER_BINDING, index) as WebGLBuffer | null,
    start: gl.getIndexedParameter(gl.UNIFORM_BUFFER_START, index) as number,
    size: gl.getIndexedParameter(gl.UNIFORM_BUFFER_SIZE, index) as number,
  }));
  const caps = [gl.BLEND, gl.DEPTH_TEST, gl.STENCIL_TEST, gl.SCISSOR_TEST, gl.CULL_FACE,
    gl.RASTERIZER_DISCARD, gl.SAMPLE_ALPHA_TO_COVERAGE, gl.SAMPLE_COVERAGE];
  const enabled = caps.map(cap => gl.isEnabled(cap));
  gl.activeTexture(gl.TEXTURE0);
  const texture = gl.getParameter(gl.TEXTURE_BINDING_2D) as WebGLTexture | null;
  const sampler = gl.getParameter(gl.SAMPLER_BINDING) as WebGLSampler | null;
  try { return action(); }
  finally {
    gl.useProgram(program); gl.bindVertexArray(vao);
    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, read); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, draw);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, texture); gl.bindSampler(0, sampler); gl.activeTexture(active);
    bindings.forEach((binding, index) => {
      if (binding.buffer && binding.size) gl.bindBufferRange(gl.UNIFORM_BUFFER, index, binding.buffer, binding.start, binding.size);
      else gl.bindBufferBase(gl.UNIFORM_BUFFER, index, binding.buffer);
    });
    gl.bindBuffer(gl.UNIFORM_BUFFER, uniform);
    gl.viewport(viewport[0], viewport[1], viewport[2], viewport[3]);
    gl.scissor(scissor[0], scissor[1], scissor[2], scissor[3]);
    gl.colorMask(mask[0], mask[1], mask[2], mask[3]);
    caps.forEach((cap, index) => enabled[index] ? gl.enable(cap) : gl.disable(cap));
  }
}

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
  const maxSize = gl.getParameter(gl.MAX_TEXTURE_SIZE) as number;
  if (gl.isContextLost() || width > maxSize || height > maxSize)
    throw new Error("GPU effect texture dimensions exceed context limits.");
  return state(gl, () => {
    const textures: WebGLTexture[] = []; const handles: number[] = [];
    let framebuffer: WebGLFramebuffer | null = null;
    const buffers: WebGLBuffer[] = [];
    let token = 0;
    const destroy = (): void => {
      for (const handle of handles) table.textures[handle] = null;
      textures.forEach(texture => gl.deleteTexture(texture));
      buffers.forEach(buffer => gl.deleteBuffer(buffer));
      gl.deleteFramebuffer(framebuffer); effects.delete(token);
    };
    try {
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
      token = registerEffectAllocation(size, handles[1], destroy);
      effects.set(token, { gl, input: textures[0], output: textures[1], framebuffer, width, height, mipLevels, buffers });
      return { token, input: handles[0], output: handles[1] };
    } catch (error) { destroy(); throw error; }
  });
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

function pipeline(gl: WebGL2RenderingContext, key: string, vertex: string, fragment: string, metadata: string): Pipeline {
  let cache = pipelines.get(gl); if (!cache) { cache = new Map(); pipelines.set(gl, cache); }
  const cached = cache.get(key); if (cached) return cached;
  const started = linking.get(gl);
  const job = started?.get(key) ?? link(gl, vertex, fragment); started?.delete(key);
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
    const count = gl.getProgramParameter(program, gl.ACTIVE_UNIFORM_BLOCKS) as number;
    for (let index = 0; index < count; index++) {
      const indices = gl.getActiveUniformBlockParameter(program, index, gl.UNIFORM_BLOCK_ACTIVE_UNIFORM_INDICES) as number[];
      const members = Array.from(indices, uniform => gl.getActiveUniform(program!, uniform)!);
      const blockName = gl.getActiveUniformBlockName(program, index);
      const mapping = bindings.uniforms.find(uniform => uniform.name === blockName);
      if (!mapping) throw new Error(`WGSL uniform block has no reflection mapping: ${members.map(m => m.name).join(',')}; reflected=${bindings.uniforms.map(u => u.name).join(',')}`);
      const size = gl.getActiveUniformBlockParameter(program, index, gl.UNIFORM_BLOCK_DATA_SIZE) as number;
      if (size > gl.getParameter(gl.MAX_UNIFORM_BLOCK_SIZE)) throw new Error("GLSL uniform block exceeds context limits.");
      const slot = mapping.binding.group === 1 ? 1 : 0;
      const offsets = gl.getActiveUniforms(program, Array.from(indices), gl.UNIFORM_OFFSET) as number[];
      // A complete sequence of vec4<f32> has identical WGSL and std140 bytes.
      // Verify both layouts before bypassing GLSL's identifier rewriting.
      if (size === mapping.size && mapping.fields.length * 4 === size &&
          mapping.fields.every((field, i) => field.offset === i * 4 && field.scalar === "f32") &&
          members.length * 16 === size && members.every(m => m.type === gl.FLOAT_VEC4 && m.size === 1) &&
          Array.from(offsets).sort((a, b) => a - b).every((offset, i) => offset === i * 16)) {
        gl.uniformBlockBinding(program, index, slot);
        blocks.push({ index, slot, size, copies: [] });
        continue;
      }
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
            const field = mapping.fields.find(field => field.name === fieldName)
              ?? mapping.fields.find(field => field.name === plain + fieldName.slice(name.length));
            if (!field) throw new Error(`WGSL field mapping unavailable for ${uniform.name}: ${fieldName}`);
            const destination = offsets[member] + element * arrays[member] + (shape.columns > 1 ? column * matrices[member] : 0) + row * 4;
            if (field.offset + 4 > mapping.size || destination + 4 > size) throw new Error("Invalid reflected uniform byte range.");
            copies.push({ source: field.offset, destination });
          }
        }
      });
      gl.uniformBlockBinding(program, index, slot); blocks.push({ index, slot, size, copies });
    }
    const result = { program, vao, blocks };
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

export function executeEffect(token: number, key: string, vertex: string, fragment: string, entry: string, metadata: string, encodedParameters: string, time = 0, deltaTime = 0, logicalWidth = 0, logicalHeight = 0, linear = false): void {
  const parameters = Uint8Array.from(atob(encodedParameters), c => c.charCodeAt(0));
  undrawn.delete(key);
  const gpu = effectGpu();
  if (gpu) {
    const handle = gpuEffects.get(token); if (!handle) throw new Error("Stale WebGPU effect lease.");
    accountEffectBytes(token, 32 + Math.max(16, Math.ceil(parameters.length / 16) * 16));
    gpu.executeGpuEffect(handle, key, vertex, fragment, entry, parameters, time, deltaTime, logicalWidth, logicalHeight, linear);
    return;
  }
  const effect = effects.get(token); if (!effect) throw new Error("Stale GPU effect texture lease.");
  const gl = effectGl().currentContext.GLctx;
  if (effect.gl !== gl || gl.isContextLost()) throw new Error("GPU effect context generation changed.");
  state(gl, () => {
    const pass = pipeline(gl, key, vertex, fragment, metadata);
    gl.useProgram(pass.program); gl.bindVertexArray(pass.vao);
    gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, effect.framebuffer);
    gl.viewport(0, 0, effect.width, effect.height); gl.colorMask(true, true, true, true);
    for (const cap of [gl.BLEND, gl.DEPTH_TEST, gl.STENCIL_TEST, gl.SCISSOR_TEST, gl.CULL_FACE,
      gl.RASTERIZER_DISCARD, gl.SAMPLE_ALPHA_TO_COVERAGE, gl.SAMPLE_COVERAGE]) gl.disable(cap);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, effect.input);
    if (effect.mipLevels > 1) {
      // Skia has flushed level 0. It wrapped the texture as single-level, so reopen the whole chain first.
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_BASE_LEVEL, 0);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAX_LEVEL, effect.mipLevels - 1);
      gl.generateMipmap(gl.TEXTURE_2D);
    }
    gl.bindSampler(0, inputSampler(gl, linear, effect.mipLevels > 1));
    const frame = new ArrayBuffer(32); const data = new DataView(frame);
    data.setUint32(0, effect.width, true); data.setUint32(4, effect.height, true);
    data.setUint32(8, effect.width, true); data.setUint32(12, effect.height, true);
    data.setFloat32(16, logicalWidth || effect.width, true); data.setFloat32(20, logicalHeight || effect.height, true);
    data.setFloat32(24, time, true); data.setFloat32(28, deltaTime, true);
    for (const block of pass.blocks) {
      const bytes = block.slot === 0 ? new Uint8Array(frame) : parameters;
      const padded = block.copies.length ? new Uint8Array(block.size) : bytes.subarray(0, block.size);
      if (padded.length !== block.size) throw new Error("GPU effect uniform bytes are incomplete.");
      for (const copy of block.copies) {
        if (copy.source + 4 > bytes.length) throw new Error("GPU effect uniform bytes are incomplete.");
        padded.set(bytes.subarray(copy.source, copy.source + 4), copy.destination);
      }
      accountEffectBytes(token, block.size);
      const buffer = gl.createBuffer(); if (!buffer) throw new Error("Effect uniform buffer allocation failed.");
      effect.buffers.push(buffer); gl.bindBuffer(gl.UNIFORM_BUFFER, buffer);
      gl.bufferData(gl.UNIFORM_BUFFER, padded, gl.STREAM_DRAW); gl.bindBufferBase(gl.UNIFORM_BUFFER, block.slot, buffer);
    }
    gl.drawArrays(gl.TRIANGLES, 0, 3);
    const error = gl.getError(); if (error !== gl.NO_ERROR) throw new Error(`WebGL GPU effect error ${error}.`);
  });
}
