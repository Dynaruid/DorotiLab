import { WorkerStartupLifetime, cleanupAll } from "./doroti.web.lifetime.js";
import { CanvasCapacityPolicy, applyCanvasCapacity, boundCanvasCapacity, useCompactCanvas } from "./doroti.web.policy.js";
import type { RendererPolicy } from "./doroti.web.policy.js";
import { FrameCostBuffer } from "./doroti.frame-cost.js";
import { validateViewEnvironment } from "./doroti.web.protocol.js";
import type { Insets, BrowserDisplayFeature } from "./doroti.web.environment.js";
import {
  configureWorkerBridge,
  commitPlatformFrame,
  discardPlatformFrame,
  drainPlatformViews,
  drainPlatformCaptures,
  dispatchWorkerAnimationFrame,
  dispatchWorkerInput,
  dispatchWorkerResizeEpoch,
  dispatchWorkerSnapshot,
  initializeManagedCallbacks,
} from "./doroti.web.js";
import {
  decodeDorotiMessage,
  dorotiProtocolVersion,
  dorotiWebGpuRendererVersion,
  DorotiRuntimeStateMachine,
} from "./doroti.web.protocol.js";
import { captureBrowserTimers } from "./doroti.web.timers.js";
import * as textures from "./doroti.web.texture-worker.js";
import { WorkerRequestMailbox } from "./doroti.web.requests.js";
import { WebGlFrameQueue } from "./doroti.web.gl-frames.js";
import { createRuntimeWithIcuDiagnostics, verifyRuntime, sameOriginRuntimeUrl, type DotnetRuntimeBuilder, type ExecutionSelection } from "./doroti.web.execution.js";

const protocolVersion = dorotiProtocolVersion;
const inboundKinds = new Set([
  "init", "snapshot", "admission-target", "input", "control-response",
  "context", "dispose", "crash", "texture", "frame-cost",
]);
const runtimeState = new DorotiRuntimeStateMachine();
const startupLifetime = new WorkerStartupLifetime(error => post("fatal", { error: `Late startup cleanup failed: ${String(error)}`, resourcesRetained: true }));
let diagnosticsEnabled = false;
let frameCost: FrameCostBuffer | undefined;
let rendererPolicy: RendererPolicy;
let capacityPolicy = new CanvasCapacityPolicy(false);
let capacityWake: ReturnType<typeof setTimeout> | undefined;
let backingReallocations = 0;
let gpuCleanupTimer: ReturnType<typeof setTimeout> | undefined;
let lastRasterActivity = 0;
let backingTransitionColorBytesEstimate = 0;

interface ResizeEpoch {
  generation: number;
  logicalWidth: number;
  logicalHeight: number;
  physicalWidth: number;
  physicalHeight: number;
  devicePixelRatio: number;
  timestampMicroseconds: number;
}

interface HostSnapshot {
  environmentGeneration: number;
  viewPadding: Insets;
  viewInsets: Insets;
  systemGestureInsets: Insets;
  displayFeatures: BrowserDisplayFeature[];
  reduceMotion: boolean;
  highContrast: boolean;
  invertColors: boolean;
  canvasId: string;
  logicalWidth: number;
  logicalHeight: number;
  devicePixelRatio: number;
  visible: boolean;
  focused: boolean;
  languageTag: string;
  languageTags?: readonly string[];
  brightness: string;
  operatingSystem: string;
  generation: number;
  surfaceGeneration: number;
  inputSequence: number;
  gpu: { api: string; vendor: string; renderer: string; hardware: boolean; softwareFallbackUsed: boolean };
  resizeEpoch: ResizeEpoch;
}

interface SurfaceExports extends textures.TextureSurface {
  ConfigureMemoryProfile(mobile: boolean, webgpu: boolean): void;
  TrimUnusedGpuResources(): void;
  InitializeBrowserTextures(url: string): Promise<void>;
  CaptureDiagnostics(): string;
  CaptureCostDiagnostics(): string;
  BeginCostInterval(): void;
  InitializeGraphite(moduleUrl: string): Promise<void>;
  RenderGraphiteFrame(requestId: number, generation: number, logicalWidth: number, logicalHeight: number,
    width: number, height: number, dpr: number, timestamp: number): string;
  DisposeGraphite(): Promise<void>;
  RenderFrame(
    requestId: number, generation: number, logicalWidth: number, logicalHeight: number,
    physicalWidth: number, physicalHeight: number, backingWidth: number, backingHeight: number,
    devicePixelRatio: number,
    timestampMicroseconds: number, framebuffer: number, stencilBits: number,
    sampleCount: number, contextGeneration: number, glStateDirty: boolean): string;
  CompleteFrame(requestId: number, generation: number, terminal: string, reason: string): void;
  ContextLost(requestId: number, generation: number): void;
  ContextRestored(): void;
}

interface PresentRequest extends ResizeEpoch {
  requestId: number;
  terminal: boolean;
  inputSequence: number;
}

interface WorkerPresenter {
  canvas: OffscreenCanvas;
  context: number;
  contextGeneration: number;
  maxRenderDimension: number;
  extension: WEBGL_lose_context | null;
  current: PresentRequest | null;
  latest: PresentRequest | null;
  draining: boolean;
  nextRequestId: number;
  contextLost: boolean;
  bitmapCreated: number;
  bitmapConsumed: number;
  bitmapClosed: number;
  activeBitmaps: number;
  frontGeneration: number;
  frontPhysicalWidth: number;
  frontPhysicalHeight: number;
}

type WorkerMode = "worker-direct-webgl" | "worker-direct-webgpu";
let webgpu: typeof import("./doroti.webgpu.js") | undefined;
let webglFrames: WebGlFrameQueue | undefined;
let rasterPhase = "idle";
let rasterPhaseStarted = 0;
function setRasterPhase(phase: string): void { rasterPhase = phase; rasterPhaseStarted = performance.now(); }
function captureRasterProgress() {
  return { phase: rasterPhase, phaseAgeMs: performance.now() - rasterPhaseStarted,
    currentRequest: presenter?.current?.requestId ?? 0, latestRequest: presenter?.latest?.requestId ?? 0,
    draining: presenter?.draining ?? false, contextLost: presenter?.contextLost ?? false,
    lastDispatchedInputSequence, runtimeState: runtimeState.state };
}
let webgpuIdentity: HostSnapshot["gpu"] | undefined;

interface EmscriptenGlRuntime {
  createContext(canvas: OffscreenCanvas, attributes: Record<string, number>): number;
  makeContextCurrent(context: number): void;
  deleteContext?(context: number): void;
  currentContext?: { GLctx: WebGL2RenderingContext };
}

interface DotnetRuntime {
  runtimeBuildInfo: { wasmEnableThreads: boolean; productVersion: string };
  localHeapViewU8(): Uint8Array;
  getAssemblyExports(name: string): Promise<unknown>;
  getConfig(): { mainAssemblyName: string };
  exit(code: number, reason?: unknown): void;
}

let snapshot: HostSnapshot | null = null;
let hostId = 0;
let surface: SurfaceExports | null = null;
let captureManagedTimers: (() => string) | null = null;
let presenter: WorkerPresenter | null = null;
let stopManagedRuntime: (() => void) | null = null;
let managedRuntime: DotnetRuntime | null = null;
let dotnetModuleUrl: string | null = null;
let execution: ExecutionSelection;
let environment: Record<string, string>;
let managedHostReady = false;
let workerMode: WorkerMode = "worker-direct-webgl";
let transferredCanvas: OffscreenCanvas | null = null;
let requestedInitialCapacity: { width: number; height: number } | null = null;
let pendingManagedSnapshot: { hostId: number; value: HostSnapshot } | null = null;
let latestAdmissionGeneration = 0;
let latestMailboxGeneration = 0;
let pendingWorkerFrame: { hostId: number; callbackId: number } | null = null;
let workerFrameRaf = 0;
let workerFrameTimer = 0;
let lastResizeAdmissionMilliseconds = Number.NEGATIVE_INFINITY;
let resizeWakeBudget = 0;
const pendingManagedInputs: Record<string, unknown>[] = [];
let lastDispatchedInputSequence = 0;
let requestSequence = 0;
const controls = new WorkerRequestMailbox<string>(256, 30000, {
  full: () => new Error("Worker control mailbox is full."),
  closed: () => new Error("Worker control owner is closed."),
  timeout: () => new Error("Worker control ACK exceeded 30 seconds."),
});
let managedPort: MessagePort | null = null;
let finishManagedRole: (() => void) | null = null;

/** Called from a JSWebWorker in the main-owned shared runtime. */
export function startSharedRuntimeRole(sessionToken: string): Promise<void> {
  if (managedPort) throw new Error("The managed render role is already connected.");
  const channel = new MessageChannel();
  managedPort = channel.port1;
  let accepted = false;
  let timer: ReturnType<typeof setTimeout>;
  const lifetime = new Promise<void>((resolve, reject) => {
    const onMessage = (event: MessageEvent): void => {
      if (event.data?.kind === "managed-accepted" && event.data.sessionToken === sessionToken
          && event.data.protocolVersion === protocolVersion) { accepted = true; clearTimeout(timer); return; }
      if (event.data?.kind === "managed-rejected" && event.data.sessionToken === sessionToken) {
        startupLifetime.close(); clearTimeout(timer); channel.port1.close(); managedPort = null;
        reject(new Error("Managed render role was rejected by its supervisor.")); return;
      }
      if (accepted) handleHostMessage(event);
    };
    channel.port1.addEventListener("message", onMessage);
    channel.port1.start();
    finishManagedRole = () => {
      clearTimeout(timer); channel.port1.removeEventListener("message", onMessage);
      channel.port1.close(); managedPort = null; resolve();
    };
    timer = setTimeout(() => {
      startupLifetime.close(); channel.port1.close(); managedPort = null;
      reject(new Error("Managed render role acceptance timed out."));
    }, 120000);
  });
  (globalThis as unknown as { postMessage(message: unknown, transfer: Transferable[]): void }).postMessage({
    protocolVersion, kind: "doroti-managed-port", sessionToken, port: channel.port2,
  }, [channel.port2]);
  return lifetime;
}

function post(kind: string, payload: Record<string, unknown> = {}, transfer: Transferable[] = []): void {
  (managedPort ?? globalThis as unknown as { postMessage(message: unknown, transfer: Transferable[]): void })
    .postMessage({ protocolVersion, hostId, kind, ...payload }, transfer);
}

function mergeNewestResizeState(value: HostSnapshot): HostSnapshot {
  if (!snapshot) return value;
  const current = snapshot;
  const keepCurrentResize = current.resizeEpoch.generation > value.resizeEpoch.generation;
  return {
    ...value,
    generation: Math.max(value.generation, current.generation),
    ...(current.environmentGeneration > value.environmentGeneration ? {
      environmentGeneration: current.environmentGeneration,
      viewPadding: current.viewPadding, viewInsets: current.viewInsets, systemGestureInsets: current.systemGestureInsets,
      displayFeatures: current.displayFeatures,
      reduceMotion: current.reduceMotion, highContrast: current.highContrast, invertColors: current.invertColors,
    } : {}),
    ...(keepCurrentResize ? {
      logicalWidth: current.resizeEpoch.logicalWidth,
      logicalHeight: current.resizeEpoch.logicalHeight,
      devicePixelRatio: current.resizeEpoch.devicePixelRatio,
      generation: Math.max(value.generation, current.generation),
      resizeEpoch: current.resizeEpoch,
    } : {}),
    surfaceGeneration: Math.max(value.surfaceGeneration, current.surfaceGeneration),
    gpu: presenter ? current.gpu : value.gpu,
  };
}

function applyManagedSnapshot(messageHostId: number, value: HostSnapshot): void {
  if (startupLifetime.closed) return;
  validateViewEnvironment(value);
  const admittedGeneration = value.resizeEpoch.generation;
  snapshot = mergeNewestResizeState(value);
  latestAdmissionGeneration = Math.max(latestAdmissionGeneration, admittedGeneration);
  latestMailboxGeneration = Math.max(latestMailboxGeneration, admittedGeneration);
  if (!managedHostReady) {
    pendingManagedSnapshot = { hostId: messageHostId, value };
    return;
  }
  dispatchWorkerSnapshot(messageHostId, JSON.stringify(snapshot));
  // Metrics admission is independent from presentation. Acknowledge it now so
  // the main thread can forward the latest ResizeObserver generation while the
  // framework/raster mailboxes coalesce older work.
  post("snapshot-applied", { generation: admittedGeneration });
}

function dispatchPendingWorkerFrame(timestamp: number): void {
  if (startupLifetime.closed) { pendingWorkerFrame = null; return; }
  const request = pendingWorkerFrame;
  pendingWorkerFrame = null;
  if (request) {
    const started = diagnosticsEnabled || frameCost ? performance.now() : 0;
    try { dispatchWorkerAnimationFrame(request.hostId, request.callbackId, timestamp); }
    finally {
      frameCost?.record(1, request.callbackId, lastDispatchedInputSequence, performance.timeOrigin + started, performance.timeOrigin + performance.now(), timestamp);
      if (diagnosticsEnabled) post("managed-raster", {
        phase: "framework-frame", callbackId: request.callbackId,
        generation: snapshot?.resizeEpoch.generation,
        epochMilliseconds: performance.timeOrigin + started,
        durationMicroseconds: Math.round((performance.now() - started) * 1000),
      });
    }
  }
}

function schedulePendingWorkerFrame(): void {
  if (startupLifetime.closed) return;
  if (!pendingWorkerFrame) return;
  if (typeof globalThis.requestAnimationFrame !== "function")
    throw new Error("Doroti direct worker requires Worker requestAnimationFrame.");
  if (workerFrameRaf === 0) {
    const scheduledRaf = globalThis.requestAnimationFrame((timestamp) => {
      // A resize wake may already have cancelled this rAF. Some browser/driver
      // combinations can still deliver a queued callback; it must not steal a
      // newer managed frame request.
      if (workerFrameRaf !== scheduledRaf) return;
      workerFrameRaf = 0;
      if (workerFrameTimer !== 0) globalThis.clearTimeout(workerFrameTimer);
      workerFrameTimer = 0;
      webgpu?.displayFrame(timestamp);
      dispatchPendingWorkerFrame(timestamp);
    });
    workerFrameRaf = scheduledRaf;
  }
  // Chromium can throttle a dedicated Worker's rAF to roughly 30 Hz while a
  // native HWND resize loop is active. During that short interval only, race
  // it with a task so latest metrics do not wait an extra refresh. Ordinary
  // animation remains strictly vsync-driven after resize settles.
  // A frame may already have been requested by animation before resize metrics
  // arrive. Arm the race for that existing rAF too instead of inheriting its
  // throttled deadline.
  if (resizeWakeBudget > 0 && workerFrameTimer === 0 &&
      performance.now() - lastResizeAdmissionMilliseconds <= 100) {
    // Keep at most two early wakes outstanding: one can release a callback that
    // was already queued for the prior epoch, while one follow-up can render the
    // newly-admitted epoch. Continuous animation then returns to rAF pacing.
    resizeWakeBudget--;
    workerFrameTimer = globalThis.setTimeout(() => {
      workerFrameTimer = 0;
      if (workerFrameRaf !== 0 && typeof globalThis.cancelAnimationFrame === "function")
        globalThis.cancelAnimationFrame(workerFrameRaf);
      workerFrameRaf = 0;
      dispatchPendingWorkerFrame(performance.now());
    }, 0);
  }
}

function adoptAdmissionResizeEpoch(
  value: ResizeEpoch | null,
  hostGeneration: number,
  advertisedGeneration: number,
): void {
  const previousGeneration = snapshot?.resizeEpoch.generation ?? 0;
  const accepted = Boolean(
    snapshot && value &&
    Number.isSafeInteger(value.generation) && value.generation > 0 &&
    value.generation === advertisedGeneration &&
    value.generation > previousGeneration &&
    Number.isFinite(value.logicalWidth) && value.logicalWidth > 0 &&
    Number.isFinite(value.logicalHeight) && value.logicalHeight > 0 &&
    Number.isSafeInteger(value.physicalWidth) && value.physicalWidth > 0 &&
    Number.isSafeInteger(value.physicalHeight) && value.physicalHeight > 0 &&
    Number.isFinite(value.devicePixelRatio) && value.devicePixelRatio > 0 &&
    Number.isFinite(value.timestampMicroseconds));
  if (accepted && snapshot && value) {
    lastResizeAdmissionMilliseconds = performance.now();
    resizeWakeBudget = Math.min(2, resizeWakeBudget + 1);
    latestAdmissionGeneration = Math.max(latestAdmissionGeneration, value.generation);
    snapshot = {
      ...snapshot,
      logicalWidth: value.logicalWidth,
      logicalHeight: value.logicalHeight,
      devicePixelRatio: value.devicePixelRatio,
      generation: Number.isSafeInteger(hostGeneration) && hostGeneration > 0
        ? Math.max(snapshot.generation, hostGeneration)
        : snapshot.generation,
      resizeEpoch: value,
    };
    if (managedHostReady) {
      dispatchWorkerResizeEpoch(
        hostId, snapshot.generation, value.generation,
        value.logicalWidth, value.logicalHeight, value.physicalWidth, value.physicalHeight,
        value.devicePixelRatio, value.timestampMicroseconds);
      // The framework may already own a pending callback, in which case the
      // metrics change correctly avoids requesting a duplicate frame. Revisit
      // that existing callback here so active-resize fallback can race a rAF
      // that was scheduled before the resize admission.
      schedulePendingWorkerFrame();
    } else {
      pendingManagedSnapshot = { hostId, value: snapshot };
    }
  }
  // This is also main's backpressure acknowledgement. Always send it, even
  // when a stale/startup target is rejected or diagnostics are disabled.
  post("admission-applied", {
    previousGeneration,
    generation: advertisedGeneration,
    mailboxGeneration: latestMailboxGeneration,
    accepted,
  });
}

function clearDirectVisibleBands(
  value: WorkerPresenter,
  width: number,
  height: number,
): void {
  const gl = currentGl(value);
  const capacityWidth = value.canvas.width;
  const capacityHeight = value.canvas.height;
  if (width > capacityWidth || height > capacityHeight)
    throw new Error(
      `Doroti direct Worker frame ${width}x${height} exceeds visible capacity ` +
      `${capacityWidth}x${capacityHeight}.`);
  gl.bindFramebuffer(gl.FRAMEBUFFER, null);
  gl.drawBuffers([gl.BACK]);
  gl.colorMask(true, true, true, true);
  gl.viewport(0, 0, capacityWidth, capacityHeight);
  // The DOM root clips this stable-capacity surface during live resize. Only a
  // shrink can expose stale pixels later, and only in the bands removed from
  // the prior exact front. Keep those bands transparent instead of clearing
  // the entire screen-sized color/depth/stencil backing on every frame.
  const previousWidth = Math.min(value.frontPhysicalWidth, capacityWidth);
  const previousHeight = Math.min(value.frontPhysicalHeight, capacityHeight);
  if (previousWidth > 0 && previousHeight > 0 &&
      (width < previousWidth || height < previousHeight)) {
    gl.enable(gl.SCISSOR_TEST);
    gl.clearColor(0, 0, 0, 0);
    if (width < previousWidth) {
      gl.scissor(
        width, capacityHeight - previousHeight,
        previousWidth - width, previousHeight);
      gl.clear(gl.COLOR_BUFFER_BIT);
    }
    if (height < previousHeight) {
      gl.scissor(
        0, capacityHeight - previousHeight,
        Math.min(width, previousWidth), previousHeight - height);
      gl.clear(gl.COLOR_BUFFER_BIT);
    }
    gl.disable(gl.SCISSOR_TEST);
  }
  // Do not call getError() in this hot path. Chromium may synchronize the GPU
  // process to answer it, turning a tiny scissored clear into a 20-50ms stall.
  // Context loss remains reported through webglcontextlost and frame failures.
  value.frontPhysicalWidth = width;
  value.frontPhysicalHeight = height;
}

function glRuntime(): EmscriptenGlRuntime {
  const scope = globalThis as typeof globalThis & {
    SkiaSharpGL?: EmscriptenGlRuntime;
    SkiaSharpModule?: { GL?: EmscriptenGlRuntime };
    Module?: { GL?: EmscriptenGlRuntime };
    GL?: EmscriptenGlRuntime;
  };
  const runtime = scope.SkiaSharpGL ?? scope.SkiaSharpModule?.GL ?? scope.Module?.GL ?? scope.GL;
  if (!runtime) throw new Error("Doroti worker could not resolve the SkiaSharp Emscripten GL runtime.");
  return runtime;
}

function currentGl(value: WorkerPresenter): WebGL2RenderingContext {
  const runtime = glRuntime();
  runtime.makeContextCurrent(value.context);
  if (!runtime.currentContext?.GLctx) throw new Error("Doroti worker WebGL2 context is not current.");
  return runtime.currentContext.GLctx;
}

function gpuIdentity(gl: WebGL2RenderingContext) {
  const debug = gl.getExtension("WEBGL_debug_renderer_info");
  const vendor = String(debug ? gl.getParameter(debug.UNMASKED_VENDOR_WEBGL) : gl.getParameter(gl.VENDOR));
  const renderer = String(debug ? gl.getParameter(debug.UNMASKED_RENDERER_WEBGL) : gl.getParameter(gl.RENDERER));
  const softwareFallbackUsed = /swiftshader|llvmpipe|software/.test(`${vendor} ${renderer}`.toLowerCase());
  return { api: "webgl2", vendor, renderer, hardware: !softwareFallbackUsed, softwareFallbackUsed };
}

function ensurePresenter(): WorkerPresenter {
  if (presenter) return presenter;
  if (!surface) throw new Error("Doroti worker managed surface exports are unavailable.");
  const canvas = transferredCanvas ?? new OffscreenCanvas(1, 1);
  if (workerMode === "worker-direct-webgpu") {
    if (!webgpu || !webgpuIdentity) throw new Error("Doroti WebGPU initialization has not completed.");
    presenter = {
      canvas, context: 0, contextGeneration: 1, maxRenderDimension: 0, extension: null,
      current: null, latest: null, draining: false, nextRequestId: 0, contextLost: false,
      bitmapCreated: 0, bitmapConsumed: 0, bitmapClosed: 0, activeBitmaps: 0,
      frontGeneration: 0, frontPhysicalWidth: 0, frontPhysicalHeight: 0,
    };
    if (snapshot) snapshot = { ...snapshot, gpu: webgpuIdentity };
    initializePresenterCapacity(presenter, webgpu.textureDimensionLimit());
    post("gpu-ready", { gpu: webgpuIdentity, contextGeneration: 1 });
    return presenter;
  }
  const runtime = glRuntime();
  const context = runtime.createContext(canvas, {
    alpha: 1, depth: 1, stencil: 8, antialias: 0, premultipliedAlpha: 1,
    preserveDrawingBuffer: 0, preferLowPowerToHighPerformance: 0,
    failIfMajorPerformanceCaveat: 0, majorVersion: 2, minorVersion: 0,
    enableExtensionsByDefault: 1, explicitSwapControl: 0, renderViaOffscreenBackBuffer: 0,
  });
  if (!context) throw new Error("Doroti worker requires an OffscreenCanvas WebGL2 context.");
  presenter = {
    canvas, context, contextGeneration: 1, maxRenderDimension: 0, extension: null,
    current: null, latest: null, draining: false, nextRequestId: 0, contextLost: false,
    bitmapCreated: 0, bitmapConsumed: 0, bitmapClosed: 0, activeBitmaps: 0,
    frontGeneration: 0, frontPhysicalWidth: 0, frontPhysicalHeight: 0,
  };
  const gl = currentGl(presenter);
  webglFrames = new WebGlFrameQueue(gl);
  initializePresenterCapacity(presenter, Math.min(gl.getParameter(gl.MAX_TEXTURE_SIZE), gl.getParameter(gl.MAX_RENDERBUFFER_SIZE)));
  presenter.extension = gl.getExtension("WEBGL_lose_context");
  canvas.addEventListener("webglcontextlost", (event) => {
    event.preventDefault();
    if (!presenter) return;
    presenter.contextLost = true;
    webglFrames?.contextLost();
    presenter.frontGeneration = 0;
    presenter.frontPhysicalWidth = 0;
    presenter.frontPhysicalHeight = 0;
    const interrupted = presenter.current;
    if (interrupted) terminal(interrupted, "failed", "worker WebGL context lost");

    presenter.current = null;
    discardPlatformFrame();
    void textures.disposeTextures(true).catch(error => post("fatal", { error: String(error) }));
    surface?.ContextLost(interrupted?.requestId ?? 0, interrupted?.generation ?? 0);
    post("context-lost", { contextGeneration: presenter.contextGeneration });
  });
  canvas.addEventListener("webglcontextrestored", () => {
    if (!presenter) return;
    post("fatal", { error: "direct Worker WebGL context restore requires canvas endpoint rebind" });
  });
  const identity = gpuIdentity(gl);
  if (snapshot) snapshot = { ...snapshot, gpu: identity };
  post("gpu-ready", { gpu: identity, contextGeneration: presenter.contextGeneration });
  return presenter;
}

function initializePresenterCapacity(value: WorkerPresenter, dimension: number): void {
  // Device limits are constant for this context generation. Querying WebGL
  // on every paint can force a synchronous GPU-process round trip in Firefox.
  value.maxRenderDimension = dimension;
  if (!snapshot) throw new Error("Canvas admission requires its owner snapshot.");
  const required = snapshot.resizeEpoch;
  const desired = requestedInitialCapacity ?? { width: required.physicalWidth, height: required.physicalHeight };
  const capacity = boundCanvasCapacity(required.physicalWidth, required.physicalHeight, desired.width, desired.height,
    { dimension, bytes: 256 * 1024 * 1024 });
  applyCanvasCapacity(value.canvas, capacity.width, capacity.height);
}

function terminal(request: PresentRequest, value: "submitted" | "superseded" | "dropped" | "failed", detail: string): void {
  if (request.terminal) return;
  request.terminal = true;
  post("terminal", {
    requestId: request.requestId, generation: request.generation, terminal: value, detail,
    queueDepth: presenter ? Number(presenter.current !== null) + Number(presenter.latest !== null) : 0,
  });
}

function requestPresent(epoch: ResizeEpoch): void {
  if (startupLifetime.closed) return;
  // Unregistering producers invalidates the renderer while shutdown drains.
  // Do not admit a new external frame lease after the disposal sweep or loss.
  if (runtimeState.state === "disposing" || runtimeState.state === "disposed" || presenter?.contextLost) return;
  const value = ensurePresenter();
  const request: PresentRequest = { ...epoch, requestId: ++value.nextRequestId, terminal: false, inputSequence: lastDispatchedInputSequence };
  if (frameCost) {
    const requestedAt = performance.timeOrigin + performance.now();
    frameCost.record(9, request.requestId, request.inputSequence, requestedAt, requestedAt);
  }
  post("present-requested", { requestId: request.requestId, epoch });
  if (value.latest) terminal(value.latest, "superseded", "latest worker request replaced");
  value.latest = request;
  scheduleDrain();
}

function scheduleDrain(): void {
  // StartWorker can request a scene containing GPU effects before the managed
  // texture module and its render owner are connected. Keep the latest request.
  if (!managedHostReady) return;
  const value = presenter;
  if (!value || value.draining || value.current || value.contextLost || !value.latest) return;
  value.draining = true;
  void drain(value);
}

async function drain(value: WorkerPresenter): Promise<void> {
  try {
    while (!value.current && !value.contextLost && value.latest) {
      const request = value.latest;
      value.latest = null;
      value.current = request;
      await render(value, request);
      value.current = null;
    }
  } finally {
    value.draining = false;
    lastRasterActivity = performance.now();
    scheduleGpuCleanup();
    if (!value.current && !value.contextLost && value.latest) scheduleDrain();
  }
}

function scheduleGpuCleanup(): void {
  if (gpuCleanupTimer !== undefined || runtimeState.state !== "ready") return;
  const delay = Math.max(1, 5000 - (performance.now() - lastRasterActivity));
  gpuCleanupTimer = setTimeout(() => {
    gpuCleanupTimer = undefined;
    if (runtimeState.state !== "ready" || presenter?.contextLost) return;
    if (presenter?.current || presenter?.latest) { lastRasterActivity = performance.now(); }
    if (performance.now() - lastRasterActivity < 5000) {
      scheduleGpuCleanup(); return;
    }
    try { surface?.TrimUnusedGpuResources(); textures.trimEffectPool(); }
    catch (error) { post("fatal", { error: `GPU cache cleanup failed: ${String(error)}` }); }
  }, delay);
}

async function render(value: WorkerPresenter, request: PresentRequest): Promise<void> {
  let webglWorkStarted = false;
  try {
    discardPlatformFrame();
    setRasterPhase("gpu-capacity");
    if (webgpu) await webgpu.waitForCapacity();
    else await webglFrames!.waitForCapacity();
    if (request.terminal || value.contextLost || runtimeState.state === "disposing"
        || runtimeState.state === "disposed" || runtimeState.state === "fatal") return;
    // Input/animation may replace the request while GPU capacity is awaited.
    // Raster only the latest queued frame instead of spending the freed slot
    // on obsolete work and adding another frame of input latency.
    if (value.latest && value.latest.requestId > request.requestId) {
      terminal(request, "superseded", "newer worker request arrived before raster");
      return;
    }
    if (!snapshot || snapshot.resizeEpoch.generation !== request.generation ||
        latestAdmissionGeneration !== request.generation) {
      terminal(request, "superseded", "worker target changed before raster");
      return;
    }
    if (capacityWake !== undefined) { clearTimeout(capacityWake); capacityWake = undefined; }
    const capacity = capacityPolicy.next(request.physicalWidth, request.physicalHeight,
      value.canvas.width, value.canvas.height, performance.now(), {
        dimension: value.maxRenderDimension, bytes: 256 * 1024 * 1024,
      });
    const capacityChanged = capacity.width !== value.canvas.width || capacity.height !== value.canvas.height;
    if (capacity.wakeAfter > 0) capacityWake = setTimeout(() => {
      capacityWake = undefined;
      if (snapshot?.visible) requestPresent(snapshot.resizeEpoch);
    }, capacity.wakeAfter);
    if (capacityChanged) {
      backingTransitionColorBytesEstimate = 4 * (value.canvas.width * value.canvas.height + capacity.width * capacity.height);
      applyCanvasCapacity(value.canvas, capacity.width, capacity.height);
      backingReallocations++;
      value.frontPhysicalWidth = 0;
      value.frontPhysicalHeight = 0;
    }
    if (webgpu) {
      const started = performance.now();
      setRasterPhase("graphite-paint");
      const result = surface!.RenderGraphiteFrame(request.requestId, request.generation,
        request.logicalWidth, request.logicalHeight, request.physicalWidth, request.physicalHeight,
        request.devicePixelRatio, request.timestampMicroseconds);
      const completed = performance.now();
      if (result !== "exact-rendered" && result !== "replay-rendered") {
        surface!.CompleteFrame(request.requestId, request.generation, "superseded", `Graphite result=${result}`);
        terminal(request, "superseded", `Graphite result=${result}`);
        return;
      }
      webgpu.submitted();
      frameCost?.record(3, request.requestId, request.inputSequence, performance.timeOrigin + started,
        performance.timeOrigin + completed, result === "exact-rendered" ? 1 : 0);
      setRasterPhase("dom-commit");
      if (!await commitPlatformFrame()) {
        surface!.CompleteFrame(request.requestId, request.generation, "superseded", "DOM placement superseded before ACK");
        terminal(request, "superseded", "DOM placement superseded before ACK");
        return;
      }
      if (capacityChanged) {
        snapshot = { ...snapshot, surfaceGeneration: snapshot.surfaceGeneration + 1 };
        dispatchWorkerSnapshot(hostId, JSON.stringify(snapshot));
      }
      value.frontGeneration = request.generation;
      value.frontPhysicalWidth = request.physicalWidth;
      value.frontPhysicalHeight = request.physicalHeight;
      surface!.CompleteFrame(request.requestId, request.generation, "submitted", "Graphite asynchronous submission");
      terminal(request, "submitted", "Graphite asynchronous submission");
      post("direct-commit", {
        sceneDisposition: result, inputSequence: request.inputSequence, requestId: request.requestId,
        generation: request.generation, commitEpochMilliseconds: performance.timeOrigin + completed,
        managedSurfaceMicroseconds: Math.round((completed - started) * 1000), directFinalizeMicroseconds: 0,
        contextGeneration: value.contextGeneration, physicalWidth: request.physicalWidth,
        physicalHeight: request.physicalHeight, logicalWidth: request.logicalWidth, logicalHeight: request.logicalHeight,
        devicePixelRatio: request.devicePixelRatio, capacityWidth: value.canvas.width, capacityHeight: value.canvas.height,
      });
      post("resource", { bitmapCreated: 0, bitmapConsumed: 0, bitmapClosed: 0, activeBitmaps: 0,
        contextGeneration: 1, rasterWidth: request.physicalWidth, rasterHeight: request.physicalHeight,
        displayWidth: value.canvas.width, displayHeight: value.canvas.height });
      return;
    }
    const gl = currentGl(value);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    gl.drawBuffers([gl.BACK]);
    gl.viewport(0, 0, value.canvas.width, value.canvas.height);
    const managedSurfaceStarted = performance.now();
    webglWorkStarted = true;
    setRasterPhase("webgl-paint");
    const result = String(surface!.RenderFrame(
      request.requestId, request.generation, request.logicalWidth, request.logicalHeight,
      request.physicalWidth, request.physicalHeight,
      value.canvas.width,
      value.canvas.height,
      request.devicePixelRatio,
      request.timestampMicroseconds, 0, 8, 0,
      value.contextGeneration, true));
    const managedSurfaceCompleted = performance.now();
    frameCost?.record(3, request.requestId, request.inputSequence, performance.timeOrigin + managedSurfaceStarted,
      performance.timeOrigin + managedSurfaceCompleted, result === "exact-rendered" ? 1 : result === "replay-rendered" ? 0 : -1);
    if (result !== "exact-rendered" && result !== "replay-rendered") {
      surface!.CompleteFrame(request.requestId, request.generation, "superseded", `managed raster result=${result}`);
      terminal(request, "superseded", `managed raster result=${result}`);
      return;
    }
    const monotonicGeneration = request.generation >= value.frontGeneration &&
      request.generation <= latestAdmissionGeneration;
    if (value.contextLost || !monotonicGeneration) {
      surface!.CompleteFrame(request.requestId, request.generation, "superseded",
        "direct visible raster superseded before monotonic commit");
      terminal(request, "superseded",
        "direct visible raster superseded before monotonic commit");
      return;
    }
    const directFinalizeStarted = performance.now();
    setRasterPhase("webgl-submit");
    clearDirectVisibleBands(
      value, request.physicalWidth, request.physicalHeight);
    webglFrames!.submitted();
    webglWorkStarted = false;
    const directFinalizeCompleted = performance.now();
    value.frontGeneration = request.generation;
    if (capacityChanged) {
      snapshot = { ...snapshot, surfaceGeneration: snapshot.surfaceGeneration + 1 };
      dispatchWorkerSnapshot(hostId, JSON.stringify(snapshot));
    }
    setRasterPhase("dom-commit");
    if (!await commitPlatformFrame()) {
        surface!.CompleteFrame(request.requestId, request.generation, "superseded", "DOM placement superseded before ACK");
        terminal(request, "superseded", "DOM placement superseded before ACK");
        return;
      }
    surface!.CompleteFrame(request.requestId, request.generation, "submitted",
      "exact direct visible framebuffer submitted in the worker");
    terminal(request, "submitted", "exact direct visible framebuffer submitted in the worker");
    post("direct-commit", {
      sceneDisposition: result,
      inputSequence: request.inputSequence,
      requestId: request.requestId, generation: request.generation,
      commitEpochMilliseconds: performance.timeOrigin + directFinalizeCompleted,
      managedSurfaceMicroseconds: Math.round(
        (managedSurfaceCompleted - managedSurfaceStarted) * 1000),
      directFinalizeMicroseconds: Math.round(
        (directFinalizeCompleted - directFinalizeStarted) * 1000),
      contextGeneration: value.contextGeneration,
      physicalWidth: request.physicalWidth, physicalHeight: request.physicalHeight,
      logicalWidth: request.logicalWidth, logicalHeight: request.logicalHeight,
      devicePixelRatio: request.devicePixelRatio,
      capacityWidth: value.canvas.width, capacityHeight: value.canvas.height,
    });
    post("resource", {
      bitmapCreated: 0, bitmapConsumed: 0, bitmapClosed: 0, activeBitmaps: 0,
      contextGeneration: value.contextGeneration,
      rasterWidth: request.physicalWidth, rasterHeight: request.physicalHeight,
      displayWidth: value.canvas.width, displayHeight: value.canvas.height,
    });
    return;
  } catch (error) {
    discardPlatformFrame();
    try { surface?.CompleteFrame(request.requestId, request.generation, "failed", String(error)); } catch { }
    terminal(request, "failed", String(error));
    if (webgpu || webglFrames?.diagnostics().failure) post("fatal", { error: String(error) });
  } finally {
    // Failed or superseded paints can have issued GPU draws too. Fence them
    // before another paint can reuse capture surfaces or submit more work.
    if (webglWorkStarted) {
      try { webglFrames!.submitted(); }
      catch (error) { post("fatal", { error: String(error) }); }
    }
    void textures.flushRetired().catch(error => post("fatal", { error: String(error) }));
    setRasterPhase("idle");
  }
}

configureWorkerBridge({
  rendererIdentity() {
    if (workerMode === "worker-direct-webgpu") return "worker-transferred-visible-canvas-graphite-dawn";
    return "worker-transferred-visible-canvas-webgl2-direct";
  },
  createHost(id, canvasId, logicalWidth, logicalHeight) {
    if (!snapshot) throw new Error("Doroti worker initial snapshot is unavailable.");
    hostId = id;
    snapshot = { ...snapshot, canvasId, logicalWidth, logicalHeight };
    return JSON.stringify(snapshot);
  },
  showHost() {
    if (!snapshot) throw new Error("Doroti worker snapshot is unavailable.");
    return JSON.stringify(snapshot);
  },
  resizeHost(_id, logicalWidth, logicalHeight) {
    if (!snapshot) throw new Error("Doroti worker snapshot is unavailable.");
    snapshot = { ...snapshot, logicalWidth, logicalHeight };
    return JSON.stringify(snapshot);
  },
  requestFrame(id, callbackId) {
    if (startupLifetime.closed) return;
    pendingWorkerFrame = { hostId: id, callbackId };
    schedulePendingWorkerFrame();
  },
  recordManagedRaster(id, phase, width, height, duration) {
    if (diagnosticsEnabled)
      post("managed-raster", { hostId: id, phase, width, height, durationMicroseconds: duration });
  },
  requestPresent(_canvasId, epoch) { requestPresent(epoch); },
  captureResizeTrace() { return "[]"; },
  closeHost(id) { post("closed", { hostId: id }); },
  resolveResourceUrl(relativeUrl) {
    return new URL(relativeUrl, execution.applicationBaseUrl).href;
  },
  postControl(kind, payload) { post("control", { controlKind: kind, payload }); },
  requestControl(kind, payload, transfer = []) {
    // A user may keep the chooser open; owner shutdown cancels remaining requests.
    return controls.request(correlationId => post("control-request", { correlationId, controlKind: kind, payload }, transfer),
      kind === "service-file-pick" ? null : controls.timeoutMilliseconds);
  },
});

function dispatchOwnerInput(message: Record<string, unknown>): void {
  const inputs = (message.inputBatch ?? message.pointerBatch ?? [message]) as Record<string, unknown>[];
  for (const input of inputs) {
    if (input.inputKind === "semantics-snapshot") { dispatchWorkerInput(input); continue; }
    lastDispatchedInputSequence = Number(input.inputSequence ?? 0);
    const started = frameCost ? performance.timeOrigin + performance.now() : 0;
    if (frameCost) {
      const sent = Number(message.sentEpochMilliseconds);
      const received = Number(message.receivedEpochMilliseconds);
      frameCost.record(6, lastDispatchedInputSequence, lastDispatchedInputSequence,
        sent, received, Number(input.ingressEpochMilliseconds));
      frameCost.record(7, lastDispatchedInputSequence, lastDispatchedInputSequence, received, started);
    }
    dispatchWorkerInput(input);
    const completed = frameCost ? performance.timeOrigin + performance.now() : 0;
    frameCost?.record(2, lastDispatchedInputSequence, lastDispatchedInputSequence, started,
      completed, Number(input.ingressEpochMilliseconds ?? 0));
    const payload = input.payload as Record<string, unknown> | undefined;
    if (input.inputKind === "pointer" && (payload?.phase === 0 || payload?.phase === 4))
      frameCost?.record(4, (payload.samples as number[]).length / 7, lastDispatchedInputSequence,
        started, completed, Number(input.ingressEpochMilliseconds ?? 0));
    if (input.inputKind === "wheel") frameCost?.record(5, 1, lastDispatchedInputSequence,
      started, completed, Number(input.ingressEpochMilliseconds ?? 0));
  }
  const payload = message.payload as Record<string, unknown> | undefined;
  if ((message.pointerAdmission === true && message.inputKind === "pointer" && (payload?.phase === 0 || payload?.phase === 4)) ||
      (message.wheelAdmission === true && message.inputKind === "wheel")) {
    post("input-ack", { inputSequence: lastDispatchedInputSequence,
      ...(frameCost ? { ackEpochMilliseconds: performance.timeOrigin + performance.now() } : {}) });
  }
}

function handleHostMessage(event: MessageEvent): void {
  let message: Record<string, unknown>;
  try {
    message = decodeDorotiMessage(event.data, inboundKinds);
  } catch (error) {
    textures.rejectTransferred(event.data);
    post("fatal", { error: String(error) });
    return;
  }
  if (startupLifetime.closed && message.kind !== "dispose" && message.kind !== "control-response") {
    textures.rejectTransferred(message); return;
  }
  switch (message.kind) {
    case "frame-cost": {
      if (!frameCost) break;
      try {
        const api = (globalThis as unknown as { __dorotiFrameCost: Record<string, () => unknown> }).__dorotiFrameCost;
        const action = String(message.action);
        if (!["reset", "capture", "diagnostics", "finish"].includes(action)) throw new Error("Unknown frame cost action.");
        // Both snapshots belong to this one Worker turn. No animation/input can
        // slip between the numeric ring and the managed allocation endpoint.
        const value = action === "finish" ? { after: api.diagnostics(), trace: api.capture() } : api[action]();
        post("frame-cost", { request: message.request, value });
      } catch (error) { post("frame-cost", { request: message.request, error: String(error) }); }
      break;
    }
    case "texture":
      void textures.textureMessage(message).then(result => post("texture-response", { request: message.request, ...result }),
        error => post("texture-response", { request: message.request, code: "Source", error: String(error) }));
      break;
    case "init":
      runtimeState.transition("booting");
      diagnosticsEnabled = Boolean(message.resizeDiagnostics);
      if (message.frameCost) frameCost = new FrameCostBuffer();
      rendererPolicy = message.policy as RendererPolicy;
      if (!rendererPolicy || rendererPolicy.selected !== message.mode)
        throw new Error("Doroti renderer policy must match the selected Worker backend.");
      capacityPolicy = new CanvasCapacityPolicy(useCompactCanvas(rendererPolicy, globalThis.navigator?.userAgent ?? ""));
      snapshot = message.snapshot as HostSnapshot;
      latestAdmissionGeneration = snapshot.resizeEpoch.generation;
      latestMailboxGeneration = snapshot.resizeEpoch.generation;
      workerMode = String(message.mode ?? "worker-direct-webgl") as WorkerMode;
      if (workerMode === "worker-direct-webgpu" && message.rendererContractVersion !== dorotiWebGpuRendererVersion)
        throw new Error("Unsupported Doroti WebGPU renderer contract version.");
      if (workerMode !== "worker-direct-webgl" && workerMode !== "worker-direct-webgpu")
        throw new Error(`Unknown Doroti worker mode '${workerMode}'.`);
      transferredCanvas = message.canvas instanceof OffscreenCanvas ? message.canvas : null;
      requestedInitialCapacity = (message.initialCapacity as { width: number; height: number } | undefined) ?? null;
      if (!transferredCanvas)
        throw new Error("Doroti direct worker init requires a transferred visible OffscreenCanvas.");
      dotnetModuleUrl = String(message.dotnetModuleUrl ?? "");
      execution = message.execution as ExecutionSelection;
      environment = message.environment as Record<string, string>;
      if (!execution || execution.runtimeLocation !== (managedPort ? "main" : "worker") || !dotnetModuleUrl ||
          execution.selected !== (managedPort ? "threaded" : "compatible"))
        throw new Error("Doroti render session requires a matching execution descriptor.");
      if (!environment || environment.DOROTI_WEB_APPLICATION_BASE_URL !== execution.applicationBaseUrl ||
          Object.values(environment).some(value => typeof value !== "string"))
        throw new Error("Doroti render session requires matching application options.");
      sameOriginRuntimeUrl(dotnetModuleUrl, execution.applicationBaseUrl);
      void startManagedRuntime();
      break;
    case "snapshot":
      applyManagedSnapshot(Number(message.hostId), message.snapshot as HostSnapshot);
      break;
    case "admission-target":
      adoptAdmissionResizeEpoch(
        (message.resizeEpoch ?? null) as ResizeEpoch | null,
        Number(message.hostGeneration),
        Number(message.generation));
      break;
    case "input":
      if (frameCost) message.receivedEpochMilliseconds = performance.timeOrigin + performance.now();
      if (!managedHostReady) {
        // Window activation can deliver focus/pointer state while the worker
        // runtime is still bootstrapping. Keep a bounded startup mailbox rather
        // than calling the not-yet-installed managed callback ABI.
        if (pendingManagedInputs.length >= 256)
          throw new Error("Doroti render owner input mailbox is full before application readiness.");
        pendingManagedInputs.push(message);
      } else {
        dispatchOwnerInput(message);
      }
      break;
    case "control-response": {
      const correlationId = Number(message.correlationId);
      if (message.error) controls.reject(correlationId, new Error(String(message.error)));
      else controls.resolve(correlationId, String(message.result ?? ""));
      break;
    }
    case "context":
      if (webgpu) {
        if (message.action === "lose") webgpu.loseDevice();
        else post("fatal", { error: "WebGPU device recovery requires an explicitly selected new session." });
        break;
      }
      if (message.action === "lose") ensurePresenter().extension?.loseContext();
      else ensurePresenter().extension?.restoreContext();
      break;
    case "dispose":
      if (gpuCleanupTimer !== undefined) { clearTimeout(gpuCleanupTimer); gpuCleanupTimer = undefined; }
      if (capacityWake !== undefined) { clearTimeout(capacityWake); capacityWake = undefined; }
      // pagehide and a terminal host failure can both request owner shutdown.
      // A runtime-owned pthread may still drain already queued port messages.
      if (runtimeState.state === "disposing" || runtimeState.state === "disposed") return;
      startupLifetime.close();
      runtimeState.transition("disposing");
      managedHostReady = false;
      pendingManagedInputs.length = 0; pendingManagedSnapshot = null;
      void (async () => {
        let consumerCompleted = true;
        const errors = await cleanupAll([
          () => { discardPlatformFrame(); },
          () => {
            if (workerFrameRaf !== 0 && typeof globalThis.cancelAnimationFrame === "function") globalThis.cancelAnimationFrame(workerFrameRaf);
            if (workerFrameTimer !== 0) globalThis.clearTimeout(workerFrameTimer);
            workerFrameRaf = workerFrameTimer = 0; resizeWakeBudget = 0; pendingWorkerFrame = null;
          },
          () => {
            for (const request of [presenter?.current, presenter?.latest]) if (request) {
              try { surface?.CompleteFrame(request.requestId, request.generation, "dropped", "worker runtime disposing"); }
              finally { terminal(request, "dropped", "worker runtime disposing"); }
            }
            if (presenter) presenter.current = presenter.latest = null;
          },
          drainPlatformCaptures,
          async () => { try { await textures.disposeTextures(); } catch (error) { consumerCompleted = false; throw error; } },
          async () => { if (webgpu) try { await webgpu.drainForShutdown(); } catch (error) { consumerCompleted = false; throw error; } },
          async () => { if (webglFrames) try { await webglFrames.drainForShutdown(); } catch (error) { consumerCompleted = false; throw error; } },
          () => { const stop = stopManagedRuntime; stopManagedRuntime = null; stop?.(); },
          drainPlatformViews,
          async () => { controls.close(); await controls.drain(); },
          // Renderer shutdown releases frozen-scene texture snapshots after
          // source unregistration. Drain those final leases before deleting GL
          // or declaring the native owner disposed.
          async () => {
            try {
              await textures.flushRetired();
              const remaining = textures.diagnostics();
              if (remaining.live !== 0 || remaining.registrations !== 0 || remaining.pending !== 0 || remaining.completions !== 0)
                throw new Error("Browser texture snapshots remain owned after renderer shutdown.");
            } catch (error) { consumerCompleted = false; throw error; }
          },
          async () => {
            if (!consumerCompleted) return; // Keep native allocations on an unconfirmed consumer timeout.
            if (webgpu) { await surface?.DisposeGraphite(); webgpu.releaseNative(); }
            else if (presenter) glRuntime().deleteContext?.(presenter.context);
          },
        ]);
        try {
          runtimeState.transition(errors.length ? "fatal" : "disposed");
          if (errors.length) post("fatal", { error: errors.map(String).join("; "), cleanupComplete: consumerCompleted,
            resourcesRetained: !consumerCompleted });
          else post("disposed", { textures: textures.diagnostics(), activeRequests: controls.pendingCount, activeReceipts: 0,
            timers: { ...JSON.parse(captureManagedTimers?.() ?? "{}"), ...captureBrowserTimers() } });
        } finally {
          if (managedPort) finishManagedRole?.();
          else if (consumerCompleted) { managedRuntime?.exit(errors.length ? 1 : 0); managedRuntime = null; close(); }
        }
      })();
      break;
    case "crash":
      post("fatal", { error: "diagnostic worker crash" });
      break;
  }
}

// A managed pthread owns its global channel. Doroti uses only its transferred
// MessagePort there, retaining strict protocol validation on that private port.
if (!(globalThis as unknown as { getDotnetRuntime?: (id: number) => unknown }).getDotnetRuntime?.(0))
  globalThis.addEventListener("message", handleHostMessage);

async function startManagedRuntime(): Promise<void> {
  try {
    post("runtime-stage", { stage: "dotnet-create" });
    const dotnetUrl = dotnetModuleUrl || new URL("../../_framework/dotnet.js", import.meta.url).href;
    const dotnetModule = managedPort ? null : await startupLifetime.wait(import(dotnetUrl)) as { dotnet: {
      withConfig(config: { disableNoCacheFetch: boolean }): unknown;
      withEnvironmentVariables(values: Record<string, string>): DotnetRuntimeBuilder<DotnetRuntime>;
    } };
    // Boot resources are fingerprinted and integrity-checked. Let HTTP caching
    // decide instead of forcing a revalidation per resource.
    dotnetModule?.dotnet.withConfig({ disableNoCacheFetch: true });
    const runtime = managedPort
      ? (globalThis as unknown as { getDotnetRuntime(id: number): DotnetRuntime }).getDotnetRuntime(0)
      : await startupLifetime.wait(createRuntimeWithIcuDiagnostics(dotnetModule!.dotnet.withEnvironmentVariables({
        ...environment, DOROTI_STANDALONE_WORKER: "1",
      })), late => { late.exit(0); });
    startupLifetime.check();
    managedRuntime = runtime;
    const actualRuntime = verifyRuntime(runtime, execution);
    post("runtime-stage", { stage: "managed-callbacks" });
    await startupLifetime.wait(initializeManagedCallbacks());
    const hostExports = await startupLifetime.wait(runtime.getAssemblyExports("Doroti.Host.Web.dll")) as {
      Doroti: { Host: { Web: { DorotiWebWorkerSurface: SurfaceExports;
        BrowserTimeProvider: { CaptureDiagnostics(): string };
        BrowserManagedRenderThread: { CaptureThreadId(): number } } } };
    };
    surface = hostExports.Doroti.Host.Web.DorotiWebWorkerSurface;
    surface.ConfigureMemoryProfile(rendererPolicy.memoryProfile === "mobile", workerMode === "worker-direct-webgpu");
    captureManagedTimers = hostExports.Doroti.Host.Web.BrowserTimeProvider.CaptureDiagnostics;
    if (workerMode === "worker-direct-webgpu") {
      if (!managedPort || !transferredCanvas) throw new Error("WebGPU requires the main-owned shared runtime and a transferred canvas.");
      webgpu = await startupLifetime.wait(import("./doroti.webgpu.js"));
      webgpuIdentity = await startupLifetime.wait(webgpu.initialize(transferredCanvas, error => {
        discardPlatformFrame();
        if (presenter) presenter.contextLost = true;
        post("fatal", { error: String(error) });
      }), async () => { await webgpu!.drainForShutdown(); webgpu!.releaseNative(); });
      if (snapshot) snapshot = { ...snapshot, gpu: webgpuIdentity };
      await startupLifetime.wait(surface.InitializeGraphite(new URL("./doroti.webgpu.js", import.meta.url).href), () => surface!.DisposeGraphite());
    }
    if (diagnosticsEnabled) Object.assign(globalThis, {
      __dorotiDirectDiagnostics: () => {
        const epochMilliseconds = performance.timeOrigin + performance.now();
        const managed = JSON.parse(surface!.CaptureDiagnostics());
        return { epochMilliseconds, completedEpochMilliseconds: performance.timeOrigin + performance.now(), managed,
          timers: { ...JSON.parse(captureManagedTimers!()), ...captureBrowserTimers() },
          webgpu: webgpu?.diagnostics() ?? null, webgl: webglFrames?.diagnostics() ?? null,
          raster: captureRasterProgress() };
      },
    });
    if (frameCost) Object.assign(globalThis, {
      __dorotiFrameCost: {
        reset: () => { frameCost!.reset(); surface!.BeginCostInterval(); },
        capture: () => frameCost!.capture(),
        diagnostics: () => {
          const started = performance.timeOrigin + performance.now();
          const managed = JSON.parse(surface!.CaptureCostDiagnostics());
          return { started, ended: performance.timeOrigin + performance.now(), managed,
            policy: rendererPolicy, webgpu: webgpu?.diagnostics() ?? null, webgl: webglFrames?.diagnostics() ?? null, textures: textures.diagnostics(),
            raster: captureRasterProgress(),
            backing: { width: transferredCanvas?.width, height: transferredCanvas?.height,
              requiredWidth: snapshot?.resizeEpoch.physicalWidth, requiredHeight: snapshot?.resizeEpoch.physicalHeight,
              colorBytesEstimate: (transferredCanvas?.width ?? 0) * (transferredCanvas?.height ?? 0) * 4,
              transitionColorBytesEstimate: backingTransitionColorBytesEstimate, reallocations: backingReallocations,
              surfaceGeneration: snapshot?.surfaceGeneration },
            wasmBytes: (runtime as unknown as { localHeapViewU8(): Uint8Array }).localHeapViewU8().byteLength };
        },
      },
    });
    const config = runtime.getConfig();
    const appExports = await startupLifetime.wait(runtime.getAssemblyExports(config.mainAssemblyName)) as {
      Doroti: { Generated: { DorotiBootstrap: { StartWorker(): Promise<string>; StopWorker(): void } } };
    };
    stopManagedRuntime = appExports.Doroti.Generated.DorotiBootstrap.StopWorker;
    post("runtime-stage", { stage: "application-start" });
    const result = await startupLifetime.wait(appExports.Doroti.Generated.DorotiBootstrap.StartWorker(), () => appExports.Doroti.Generated.DorotiBootstrap.StopWorker());
    post("runtime-stage", { stage: "application-started" });
    await startupLifetime.wait(surface.InitializeBrowserTextures(new URL("./doroti.web.texture-worker.js", import.meta.url).href));
    startupLifetime.check();
    textures.initializeTextures(surface, webgpu, () => {
      currentGl(ensurePresenter());
      return (globalThis as unknown as { SkiaSharpGL: Parameters<typeof textures.initializeTextures>[2] extends () => infer T ? T : never }).SkiaSharpGL;
    }, () => ensurePresenter().canvas, (textureId, error) => post("texture-error", {
      textureId, code: error instanceof DOMException ? error.name : "Source", error: String(error) }));
    // Unused effect textures wait here for the next frame; a phone keeps fewer of them.
    textures.configureEffectPool((rendererPolicy.memoryProfile === "mobile" ? 32 : 128) * 1024 * 1024);
    managedHostReady = true;
    runtimeState.transition("ready");
    if (pendingManagedSnapshot) {
      const pending = pendingManagedSnapshot;
      pendingManagedSnapshot = null;
      applyManagedSnapshot(pending.hostId, pending.value);
    }
    for (const input of pendingManagedInputs.splice(0)) {
      dispatchOwnerInput(input);
    }
    scheduleDrain();
    post("runtime-ready", { result, pointerAdmission: true, wheelAdmission: true, mainManagedRuntimeCount: managedPort ? 1 : 0,
      workerManagedRuntimeCount: managedPort ? 0 : 1, sharedRuntimeRenderThread: !!managedPort,
      renderThreadId: hostExports.Doroti.Host.Web.BrowserManagedRenderThread.CaptureThreadId(),
      runtimeThreads: actualRuntime.threads, sharedHeap: actualRuntime.sharedHeap, runtimeVersion: actualRuntime.version,
      workerIsolated: crossOriginIsolated });
  } catch (error) {
    if (startupLifetime.closed) return;
    post("fatal", { error: String(error instanceof Error ? error.stack ?? error.message : error) });
    handleHostMessage(new MessageEvent("message", { data: { protocolVersion, kind: "dispose" } }));
  }
}
