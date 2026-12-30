export async function read(): Promise<Uint8Array> {
  const executionModule = new URL("../_content/Doroti.Host.Web/doroti.web.execution.js", import.meta.url);
  const { probeExecutionCapabilities } = await import(executionModule.href) as {
    probeExecutionCapabilities(): { secureContext: boolean; isolated: boolean; sharedMemory: boolean };
  };
  const capabilities = probeExecutionCapabilities();
  const page = document.documentElement.dataset;
  const host = document.querySelector<HTMLElement>("#app .doroti-root")?.dataset;
  const worker = host?.dorotiWorkerRuntime === "ready" ? host : undefined;

  return new TextEncoder().encode(JSON.stringify({
    crossOriginIsolated: capabilities.isolated,
    secureContext: capabilities.secureContext,
    sharedMemoryAvailable: capabilities.sharedMemory,
    requestedRenderer: page.dorotiRendererRequested,
    activeRenderer: worker && page.dorotiRenderer,
    renderers: [
      { name: "worker-direct-webgl", unavailable: null },
      { name: "worker-direct-webgpu", unavailable: await webGpuBlocker(page) },
    ],
    workerIsolated: readFlag(worker?.dorotiRenderWorkerIsolated),
    executionMode: page.dorotiExecutionMode,
    sharedHeap: readFlag(worker?.dorotiRuntimeSharedHeap),
  }));
}

/**
 * Why WebGPU cannot start here. The app does not fall back from a renderer the page URL asks
 * for, so the Settings menu refuses one that would leave the page without an app.
 */
async function webGpuBlocker(page: DOMStringMap): Promise<string | null> {
  if (!page.dorotiBootstrapRenderers?.split(",").includes("worker-direct-webgpu"))
    return `Not in the ${page.dorotiExecutionMode} runtime`;
  const gpu = (navigator as Navigator & { gpu?: { requestAdapter(): Promise<unknown> } }).gpu;
  if (!gpu) return "This browser has no WebGPU";
  return await gpu.requestAdapter().catch(() => null) ? null : "This device has no WebGPU adapter";
}

function readFlag(value: string | undefined): boolean | undefined {
  return value === undefined ? undefined : value === "true";
}
