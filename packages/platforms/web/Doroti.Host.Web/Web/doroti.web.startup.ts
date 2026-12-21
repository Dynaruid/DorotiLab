// Startup checks and URLs shared by the loader and the host module. The loader
// imports this small module to start the threaded runtime before the host
// module graph has loaded; both must reach the same decisions.
export type DorotiRendererMode = "worker-direct-webgl" | "worker-direct-webgpu";

let offscreenWebGl2: boolean | undefined;
/** Whether OffscreenCanvas offers WebGL2. The probe context is released at once. */
export function offscreenWebGl2Available(): boolean {
  if (offscreenWebGl2 === undefined) {
    const context = new OffscreenCanvas(1, 1).getContext("webgl2");
    context?.getExtension("WEBGL_lose_context")?.loseContext();
    offscreenWebGl2 = !!context;
  }
  return offscreenWebGl2;
}

/** Fail before any .NET module is imported when the renderer cannot start. */
export function assertRendererStart(mode: DorotiRendererMode, runtimeLocation: "main" | "worker",
  renderers: readonly DorotiRendererMode[]): void {
  if (mode === "worker-direct-webgpu" && runtimeLocation !== "main")
    throw new Error("Doroti WebGPU requires runtimeLocation=main and a threaded build.");
  if (!renderers.includes(mode))
    throw new Error(`DOROTIWEB052: Renderer '${mode}' is not supported by the selected execution variant.`);
  if (typeof Worker === "undefined" || typeof OffscreenCanvas === "undefined" ||
      typeof HTMLCanvasElement.prototype.transferControlToOffscreen !== "function")
    throw new Error(`Doroti ${mode} required browser capabilities are unavailable.`);
  if (mode === "worker-direct-webgl" && !offscreenWebGl2Available())
    throw new Error("Doroti requires OffscreenCanvas WebGL2 support.");
}

/**
 * The single-variant .NET loader URL. hostModuleUrl is the URL doroti.web.js
 * was (or will be) loaded from, after import-map resolution.
 */
export function resolveCurrentDotnetModuleUrl(hostModuleUrl: string): string {
  const stableUrl = new URL("./_framework/dotnet.js", document.baseURI).href;
  // The development static-web-assets loader fingerprints the host module and
  // pairs the stable dotnet alias with the current native Skia relink. The
  // published module is served under its stable name and must receive the
  // document import map's fingerprinted standalone runtime URL instead.
  if (!new URL(hostModuleUrl).pathname.endsWith("/doroti.web.js")) return stableUrl;
  for (const script of document.querySelectorAll<HTMLScriptElement>('script[type="importmap"]')) {
    try {
      const imports = (JSON.parse(script.textContent ?? "{}") as { imports?: Record<string, string> }).imports;
      const mapped = imports?.["./_framework/dotnet.js"] ?? imports?.["/_framework/dotnet.js"];
      if (mapped) return new URL(mapped, document.baseURI).href;
    } catch {
      // Ignore unrelated or malformed maps and use the stable development alias.
    }
  }
  return stableUrl;
}
