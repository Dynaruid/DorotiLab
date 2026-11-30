import type { NativeIdentity, NativeResource } from "./doroti.web.platform-views.js";

interface Options {
  Html?: string; Profile?: number; AllowedOrigins?: string[]; MessageOrigins?: string[];
  Resources?: Record<string, { ResourceKey: string; MimeType: string }>;
}

interface Command {
  Operation: number;
  Text?: string | null;
  DocumentGeneration?: number;
  NavigationRequestId?: number;
  JavaScriptMode?: number;
  FunctionName?: string | null;
}

interface Navigation {
  id: number;
  request: number;
  htmlMarker?: string;
  previous?: Document;
  requestedOrigin?: string;
  requestedUrl?: string;
}

interface ScriptResult { Json: string | null; IsUndefined: boolean }
interface PageReply { json?: string; undefined?: boolean; code?: number; error?: string }

export class WebViewFailure extends Error {
  constructor(readonly code: number, message: string) { super(message); }
}

const fail = (code: number, message: string): never => { throw new WebViewFailure(code, message); };
const utf8 = new TextEncoder();

function serialize(value: unknown, limit: number): ScriptResult {
  if (value === undefined) return { Json: null, IsUndefined: true };
  try {
    const json = JSON.stringify(value);
    if (json === undefined || utf8.encode(json).length > limit) throw Error("Value has no JSON representation or exceeds the result limit.");
    return { Json: json, IsUndefined: false };
  } catch (error) {
    return fail(8, String(error));
  }
}

/** BrowserDefault uses the browser's profile. Only verified same-origin documents expose script APIs. */
export class BrowserWebView implements NativeResource {
  readonly element: HTMLIFrameElement;
  #closed = false;
  #navigation = 0;
  #generation = 0;
  #loading?: Navigation;
  #document?: Document;
  #known = false;
  #url: string | null = null;
  #lastMessage = 0;
  #nonce = "";
  #opaqueMessageOrigin?: string;
  #bridgeReady = false;
  #pending = new Set<Promise<unknown>>();
  #focusedDocument?: Document;
  #focusTimer = 0;
  #request = 0;
  readonly #cancelPending = new Set<(error: WebViewFailure) => void>();
  readonly #pageCalls = new Map<number, (response: PageReply) => void>();

  constructor(readonly identity: NativeIdentity, readonly options: Options,
    readonly changed: (event: Record<string, unknown>) => void, document: Document) {
    if (options.Profile !== 2) fail(2, "iframes require BrowserDefault; ephemeral and named/shared native profiles are unavailable.");
    if (Object.keys(options.Resources ?? {}).length) fail(2, "Use a same-origin deployed URL for browser app content; native resource schemes are unavailable.");
    this.element = document.createElement("iframe");
    this.element.title = "Web content";
    this.element.style.border = "0";
    // The embedding app grants its own same-origin content access to the parent.
    this.element.sandbox.add("allow-scripts", "allow-same-origin", "allow-forms");
    this.element.referrerPolicy = "no-referrer";
    this.element.addEventListener("load", this.#loaded);
    document.defaultView!.addEventListener("message", this.#message);
    document.defaultView!.addEventListener("blur", this.#windowBlur);
    this.#html(options.Html ?? "<!doctype html><title>WebView</title>", 0);
  }

  #notify(kind: number, navigation?: Navigation, extra: Record<string, unknown> = {}): void {
    if (!this.#closed) this.changed({ identity: this.identity, NavigationId: navigation?.id ?? this.#navigation,
      DocumentGeneration: this.#generation, NavigationRequestId: navigation?.request ?? 0,
      Kind: kind, Url: this.#url, DocumentReady: !!this.#document, ...extra });
  }

  #begin(request: number): Navigation {
    this.#end(4, "Navigation was replaced by a newer request.");
    const navigation = { id: ++this.#navigation, request, previous: this.#readDocument() };
    this.#loading = navigation;
    this.#notify(0, navigation);
    return navigation;
  }

  #end(code: number, message: string): void {
    if (!this.#loading) return;
    const navigation = this.#loading;
    this.#loading = undefined;
    this.#notify(3, navigation, { Error: message, FailureCode: code });
  }

  #html(html: string, request: number): void {
    if (utf8.encode(html).length > 2 * 1024 * 1024) fail(3, "HTML exceeds 2 MiB.");
    const navigation = this.#begin(request);
    navigation.htmlMarker = "doroti:" + crypto.randomUUID();
    this.element.srcdoc = "<!--" + navigation.htmlMarker + "-->" + html;
  }

  #readDocument(): Document | undefined {
    try { return this.element.contentWindow?.document; } catch { return undefined; }
  }

  #retire(error: WebViewFailure): void {
    for (const reject of this.#cancelPending) reject(error);
    this.#cancelPending.clear();
    this.#pageCalls.clear();
    this.#pending = new Set();
    this.#bridgeReady = false;
    this.#nonce = "";
    this.#opaqueMessageOrigin = undefined;
    this.#lastMessage = 0;
    this.#focusedDocument?.removeEventListener("focusin", this.#focused);
    if (this.#focusedDocument === this.#readDocument()) {
      const view = this.#focusedDocument?.defaultView;
      view?.removeEventListener("hashchange", this.#sameDocumentLocation);
      view?.removeEventListener("popstate", this.#sameDocumentLocation);
      view?.navigation?.removeEventListener("currententrychange", this.#sameDocumentLocation);
    }
    this.#focusedDocument = undefined;
  }

  #loaded = (): void => {
    if (this.#closed) return;
    const document = this.#readDocument();
    const navigation = this.#loading;
    if (document && (document.readyState !== "complete" ||
      (document.URL === "about:blank" && !navigation?.htmlMarker))) return;
    if (navigation?.htmlMarker && document?.firstChild?.nodeValue !== navigation.htmlMarker) return;
    if (document && (document === this.#document || document === navigation?.previous)) return;

    const active = navigation ?? this.#begin(0);
    this.#retire(new WebViewFailure(4, "Document changed."));
    this.#document = document;
    this.#known = !!document;
    this.#url = document?.URL ?? null;
    this.#generation++;
    this.#loading = undefined;
    if (!document) {
      if (active.requestedOrigin && this.options.MessageOrigins?.includes(active.requestedOrigin)) {
        // Keep the opt-in message channel for a cooperative remote page. The
        // browser enforces targetOrigin even when the final URL is opaque.
        this.#opaqueMessageOrigin = active.requestedOrigin;
        this.#sendInitialization(active.requestedOrigin);
      }
      // An iframe load event exposes neither the remote document nor a
      // distinction between a rendered frame and one blocked by the browser.
      this.#notify(7, active);
      return;
    }

    this.#focusedDocument = document;
    document.addEventListener("focusin", this.#focused);
    const view = document.defaultView;
    view?.addEventListener("hashchange", this.#sameDocumentLocation);
    view?.addEventListener("popstate", this.#sameDocumentLocation);
    view?.navigation?.addEventListener("currententrychange", this.#sameDocumentLocation);
    this.#notify(1, active);
    this.#notify(2, active);
    this.#installBridge(document);
  };

  #sameDocumentLocation = (): void => {
    const document = this.#readDocument();
    if (!document || document !== this.#document || document.URL === this.#url) return;
    this.#url = document.URL;
    if (this.#loading?.previous === document && this.#loading.requestedUrl === document.URL) {
      const navigation = this.#loading;
      this.#loading = undefined;
      this.#notify(2, navigation);
    } else {
      this.#notify(6);
    }
  };

  #focused = (): void => { if (!this.#closed) this.changed({ identity: this.identity, focused: true }); };
  #windowBlur = (): void => {
    clearTimeout(this.#focusTimer);
    this.#focusTimer = globalThis.setTimeout(() => {
      this.#focusTimer = 0;
      if (this.element.ownerDocument.activeElement === this.element) this.#focused();
    }, 0);
  };

  #installBridge(document: Document): void {
    const owner = this.element.ownerDocument.defaultView!;
    const view = document.defaultView as (Window & { eval(code: string): unknown }) | null;
    if (!view || !this.options.MessageOrigins?.includes(owner.location.origin)) return;
    this.#nonce = crypto.randomUUID();
    const origin = JSON.stringify(owner.location.origin);
    const nonce = JSON.stringify(this.#nonce);
    const script = `
      (() => {
        const nonce = ${nonce};
        const functions = new Map();
        let requestId = 0;
        const send = response => parent.postMessage({ ...response, type: "doroti-webview-bridge",
          version: 1, nonce, documentGeneration: ${this.#generation} }, ${origin});
        window.doroti = {
          postMessage(name, value) { send({ name, requestId: ++requestId, json: JSON.stringify(value) }); },
          register(name, callback) {
            if (typeof name !== "string" || !name || name.length > 128 ||
                typeof callback !== "function") throw new TypeError("Invalid page function.");
            functions.set(name, callback);
          },
          ready() { send({ kind: "ready" }); },
          _invoke(token, id, name, args) {
            if (token !== nonce) return false;
            (async () => {
              let value;
              try {
                if (!functions.has(name)) throw new Error("Page function is not registered.");
                value = await functions.get(name)(args);
              } catch (error) {
                send({ kind: "reply", requestId: id, code: 12, error: String(error).slice(0, 4096) });
                return;
              }
              try {
                if (value === undefined) {
                  send({ kind: "reply", requestId: id, undefined: true });
                  return;
                }
                const json = JSON.stringify(value);
                if (json === undefined || new TextEncoder().encode(json).length > 64000)
                  throw new Error("Page result has no JSON representation or exceeds the message limit.");
                send({ kind: "reply", requestId: id, json });
              } catch (error) {
                send({ kind: "reply", requestId: id, code: 8, error: String(error).slice(0, 4096) });
              }
            })();
            return true;
          }
        };
        window.dispatchEvent(new Event("doroti-ready"));
      })()
    `;
    try {
      view.eval(script);
      // Preserve the initialization event used by pages that only send messages.
      this.#sendInitialization(owner.location.origin);
    } catch {
      // The page can prohibit eval with its own CSP.
    }
  }

  #sendInitialization(origin: string): void {
    this.#nonce ||= crypto.randomUUID();
    this.element.contentWindow?.postMessage({ type: "doroti-webview-init", version: 1,
      documentGeneration: this.#generation, nonce: this.#nonce }, origin);
  }

  #message = (event: MessageEvent): void => {
    if (this.#closed || event.source !== this.element.contentWindow ||
      !this.options.MessageOrigins?.includes(event.origin)) return;
    const active = this.#document && this.#readDocument() === this.#document;
    if (!active && (this.#loading || event.origin !== this.#opaqueMessageOrigin)) return;
    const data = event.data;
    if (!this.#nonce || !data || data.version !== 1 || data.nonce !== this.#nonce ||
      data.documentGeneration !== this.#generation) return;

    if (data.type === "doroti-webview-bridge") {
      if (!active) return;
      if (data.kind === "ready" && !this.#bridgeReady) {
        this.#bridgeReady = true;
        this.#notify(8);
        return;
      }
      if (data.kind === "reply") {
        const complete = this.#pageCalls.get(data.requestId);
        if (complete) {
          this.#pageCalls.delete(data.requestId);
          complete(data);
        }
        return;
      }
    } else if (data.type !== "doroti-webview-message") {
      return;
    }

    if (!Number.isSafeInteger(data.requestId) || data.requestId <= this.#lastMessage ||
      typeof data.name !== "string" || !data.name || data.name.length > 128 || typeof data.json !== "string" ||
      utf8.encode(data.json).length > 65536) return;
    try { JSON.parse(data.json); } catch { return; }
    this.#lastMessage = data.requestId;
    this.#notify(5, undefined, { MessageName: data.name, MessageJson: data.json, MessageRequestId: data.requestId });
  };

  #state(): Record<string, unknown> {
    const observable = !!this.#document && this.#readDocument() === this.#document;
    const usable = observable && !this.#loading;
    return { RequestId: 0, NavigationId: this.#navigation, DocumentGeneration: this.#generation,
      Url: observable ? this.#document!.URL : this.#url,
      Title: usable ? this.#document!.title : null,
      IsLoading: !!this.#loading, CanGoBack: false, CanGoForward: false,
      HistoryKnown: false, NavigationStateKnown: this.#known && observable, DocumentReady: usable,
      BridgeReady: usable && this.#bridgeReady,
      Features: { Navigation: true, JavaScript: usable, JavaScriptPromises: true,
        PageCalls: !!this.options.MessageOrigins?.length, Reload: usable,
        Stop: observable, EphemeralProfile: false, SharedPersistentProfile: false,
        ClearAllData: false, ScriptMessages: !!this.options.MessageOrigins?.length,
        AppContentScheme: false, FirstContentFrame: false, BrowserDefaultProfile: true } };
  }

  #view(command: Command): Window & { eval(code: string): unknown } {
    if (command.DocumentGeneration && command.DocumentGeneration !== this.#generation) fail(4, "Document changed.");
    if (this.#loading) fail(0, "Wait for the iframe load event.");
    if (!this.#document || this.#readDocument() !== this.#document) fail(2, "JavaScript requires a verified same-origin document.");
    return this.#document!.defaultView as Window & { eval(code: string): unknown };
  }

  async #wait<T>(execution: Promise<T>, timeout: number): Promise<T> {
    const queue = this.#pending;
    queue.add(execution);
    void execution.then(() => queue.delete(execution), () => queue.delete(execution));
    const document = this.#document;
    const generation = this.#generation;
    let cancel!: (error: WebViewFailure) => void;
    const interrupted = new Promise<never>((_, reject) => { cancel = reject; this.#cancelPending.add(reject); });
    const timer = globalThis.setTimeout(() => cancel(new WebViewFailure(9, "JavaScript response timed out.")), timeout);
    try {
      const result = await Promise.race([execution, interrupted]);
      if (this.#closed) fail(1, "WebView closed during JavaScript.");
      if (generation !== this.#generation || document !== this.#readDocument()) fail(4, "Document changed during JavaScript.");
      return result;
    } finally {
      globalThis.clearTimeout(timer);
      this.#cancelPending.delete(cancel);
    }
  }

  async execute(command: Command): Promise<Record<string, unknown>> {
    if (this.#closed) fail(1, "WebView is closed.");
    const request = command.NavigationRequestId ?? 0;
    switch (command.Operation) {
      case 0: case 1: return this.#state();
      case 2: {
        let url: URL;
        try { url = new URL(command.Text ?? ""); } catch { return fail(3, "Navigation requires an absolute HTTP(S) URL."); }
        if (!["https:", "http:"].includes(url.protocol) || url.username || url.password) fail(3, "Only HTTP(S) navigation is allowed.");
        if (this.options.AllowedOrigins != null && !this.options.AllowedOrigins.includes(url.origin)) fail(3, "Navigation origin was not allowed.");
        const navigation = this.#begin(request);
        navigation.requestedOrigin = url.origin;
        navigation.requestedUrl = url.href;
        this.element.src = url.href;
        this.element.removeAttribute("srcdoc");
        break;
      }
      case 3: this.#html(command.Text ?? "", request); break;
      case 4: {
        const view = this.#view(command);
        this.#begin(request);
        view.location.reload();
        break;
      }
      case 5: {
        const document = this.#readDocument();
        if (!document) fail(2, "Cross-origin stop is unavailable.");
        document!.defaultView?.stop();
        this.#end(11, "Navigation was stopped.");
        break;
      }
      case 6: case 7: fail(2, "iframe history is shared with the browser and cannot be queried safely.");
      case 8: {
        const view = this.#view(command);
        if (this.#pending.size >= 32) fail(7, "JavaScript queue is full.");
        let value: unknown;
        try { value = view.eval(command.Text ?? "undefined"); } catch (error) { return fail(5, String(error)); }
        if (command.JavaScriptMode === 1) {
          if (value && typeof (value as PromiseLike<unknown>).then === "function") {
            void Promise.resolve(value).catch(() => {});
            fail(2, "Promise results are unsupported in immediate mode.");
          }
        } else {
          try { value = await this.#wait(Promise.resolve(value), 30_000); }
          catch (error) { if (error instanceof WebViewFailure) throw error; return fail(5, String(error)); }
        }
        if (this.#readDocument() !== this.#document) fail(4, "Document changed during JavaScript.");
        return { ...this.#state(), ...serialize(value, 2 * 1024 * 1024) };
      }
      case 9: fail(2, "A browser iframe cannot clear the user's shared browser profile.");
      case 10: {
        if (!this.options.MessageOrigins?.length) fail(2, "Page messaging is disabled.");
        const view = this.#view(command);
        if (!this.#bridgeReady) fail(0, "Wait for the page bridge to acknowledge readiness.");
        if (!command.FunctionName || command.FunctionName.length > 128) fail(3, "A page function name must contain 1 to 128 characters.");
        if (this.#pageCalls.size >= 16) fail(7, "At most 16 page calls may be pending.");
        const args = command.Text ?? "null";
        try { JSON.parse(args); } catch { return fail(3, "Page call arguments must be JSON."); }
        const id = ++this.#request;
        const execution = new Promise<PageReply>(resolve => this.#pageCalls.set(id, resolve));
        try {
          const sent = view.eval("window.doroti?._invoke(" + JSON.stringify(this.#nonce) + "," + id + "," +
            JSON.stringify(command.FunctionName) + ",JSON.parse(" + JSON.stringify(args) + "))");
          if (sent !== true) fail(4, "The target page bridge is no longer active.");
        } catch (error) {
          this.#pageCalls.delete(id);
          throw error;
        }
        const reply = await this.#wait(execution, 15_000);
        if (reply.error) fail(reply.code === 8 ? 8 : 12, String(reply.error));
        if (reply.undefined === true) return { ...this.#state(), Json: null, IsUndefined: true };
        if (typeof reply.json !== "string" || utf8.encode(reply.json).length > 64 * 1024) return fail(8, "Invalid page response.");
        try { JSON.parse(reply.json); } catch { return fail(8, "Invalid page response."); }
        return { ...this.#state(), Json: reply.json, IsUndefined: false };
      }
      default: fail(3, "Unknown WebView operation.");
    }
    return this.#state();
  }

  dispose(): void {
    if (this.#closed) return;
    this.#closed = true;
    this.#retire(new WebViewFailure(1, "WebView closed."));
    this.element.removeEventListener("load", this.#loaded);
    this.element.ownerDocument.defaultView!.removeEventListener("message", this.#message);
    this.element.ownerDocument.defaultView!.removeEventListener("blur", this.#windowBlur);
    clearTimeout(this.#focusTimer);
    this.element.remove();
    this.element.removeAttribute("srcdoc");
    this.element.src = "about:blank";
  }
}
