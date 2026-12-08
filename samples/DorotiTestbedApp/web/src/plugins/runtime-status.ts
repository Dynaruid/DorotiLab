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
    workerIsolated: readFlag(worker?.dorotiRenderWorkerIsolated),
    executionMode: page.dorotiExecutionMode,
    sharedHeap: readFlag(worker?.dorotiRuntimeSharedHeap),
  }));
}

function readFlag(value: string | undefined): boolean | undefined {
  return value === undefined ? undefined : value === "true";
}
