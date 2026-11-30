import assert from "node:assert/strict";
import { createServer } from "node:http";
import { expect } from "@playwright/test";

export async function checkWebView(page, origin, ready) {
  const external = createServer((request, response) => {
    const headers = {
      "Content-Type": "text/html", "Cross-Origin-Resource-Policy": "cross-origin",
      "Cross-Origin-Embedder-Policy": "require-corp", "Cache-Control": "no-store",
    };
    if (request.url === "/blocked") headers["X-Frame-Options"] = "DENY";
    response.writeHead(200, headers).end(`
      <!doctype html><title>Remote frame</title><label>Remote frame input <input></label>
      <script>
        addEventListener("message", event => {
          if (event.source !== parent || event.origin !== ${JSON.stringify(origin)} ||
              event.data?.type !== "doroti-webview-init") return;
          parent.postMessage({ ...event.data, type: "doroti-webview-message",
            requestId: 1, name: "remote-ready", json: "null" }, event.origin);
        });
      </script>`);
  });
  await new Promise(done => external.listen(0, "127.0.0.1", done));
  try {
    const remote = "http://127.0.0.1:" + external.address().port;
    await page.goto(origin + "/?dorotiSample=webview&dorotiResizeDiagnostics=1");
    await ready(page);
    // The public controller, worker mailbox, composition slot and toolbar all
    // participate in this path. Wait on the accessible buttons and state.
    const button = name => page.getByRole("button", { name, exact: true });
    const toolbarIcon = async (name, index) => {
      const named = button(name);
      return await named.count() ? named : button("").nth(index);
    };
    const labels = async text => page.waitForFunction(target =>
      [...document.querySelectorAll("[aria-label]")].some(node => node.getAttribute("aria-label")?.includes(target)), text);
    const frame = page.frameLocator("[data-doroti-platform-view] iframe").first();
    await expect(button("Read title with JS")).toBeEnabled({ timeout: 30_000 });
    await button("Read title with JS").click({ force: true });
    await labels('JavaScript result: "Doroti WebView sample"');
    await button("Open app page").click({ force: true });
    await frame.getByRole("textbox", { name: "App page input" }).waitFor();
    await expect(button("Send page settings")).toBeEnabled({ timeout: 30_000 });
    await button("Send page settings").click({ force: true });
    await expect(frame.locator("#settings")).toHaveText("Theme: forest");
    await labels('JavaScript result: {"theme":"forest","title":"App content"}');
    await button("Page error").click({ force: true });
    await labels("Page settings rejected.");
    await button("Call then navigate").click({ force: true });
    await labels("Page call ended when the document changed.");

    async function navigate(url) {
      await page.getByRole("textbox", { name: "Address", exact: true }).click({ force: true });
      await page.waitForFunction(() => document.activeElement?.id === "doroti-ime");
      await page.keyboard.press("Control+a");
      await page.keyboard.insertText(url);
      await button("Go").click({ force: true });
    }
    await navigate(remote + "/allowed");
    await frame.getByRole("textbox", { name: "Remote frame input" }).waitFor();
    await labels("Page availability is unverified");
    await expect(button("Read title with JS")).toBeDisabled();
    await expect(await toolbarIcon("Reload", 2)).toBeDisabled();
    await navigate(remote + "/blocked");
    await expect.poll(() => page.frames().some(item => item.url().includes("/allowed"))).toBe(false);
    await labels("Page availability is unverified");
    await expect(button("Read title with JS")).toBeDisabled();
    await (await toolbarIcon("Local sample", 4)).click({ force: true });
    await expect(button("Read title with JS")).toBeEnabled({ timeout: 30_000 });
    await expect(await toolbarIcon("Reload", 2)).toBeEnabled();

    // Exercise results the sample does not put in its toolbar and distinguish
    // a hidden iframe from an actually disposed native identity.
    const adapter = await page.evaluate(async ({ appPage, remote }) => {
      const { BrowserWebView } = await import(new URL("./_content/Doroti.Host.Web/doroti.web.webview.js", document.baseURI).href);
      const events = [];
      const native = new BrowserWebView({ owner: "96", id: "1", generation: "1" },
        { Profile: 2, MessageOrigins: [location.origin, new URL(remote).origin] }, event => events.push(event), document);
      native.element.style.position = "absolute";
      native.element.style.top = "0";
      document.body.append(native.element);
      const exec = (Operation, settings = {}) => native.execute({ Operation, ...settings });
      const observe = async test => {
        for (let i = 0; i < 80; i++) {
          const result = events.find(test);
          if (result) return result;
          await new Promise(resolve => setTimeout(resolve, 25));
        }
        throw Error("Expected event missing. " + JSON.stringify(events));
      };
      const error = async promise => {
        try { await promise; return null; } catch (e) { return e.code; }
      };
      try {
        await observe(e => e.Kind === 2);
        const initial = await exec(1);
        const output = {
          nullValue: await exec(8, { Text: "null" }),
          undefinedValue: await exec(8, { Text: "undefined" }),
          array: await exec(8, { Text: "[1,{v:'two'}]" }),
          primitive: await exec(8, { Text: "true" }),
          exception: await error(exec(8, { Text: "throw Error('controlled failure')" })),
          serialization: await error(exec(8, { Text: "1n" })),
          promiseUnsupported: await error(exec(8, { Text: "Promise.resolve(4)", JavaScriptMode: 1 })),
          promiseRejected: await error(exec(8, { Text: "Promise.reject(Error('rejected'))", JavaScriptMode: 2 })),
          promiseValue: await exec(8, { Text: "Promise.resolve(4)", JavaScriptMode: 2 }),
          beforeBridge: await error(exec(10, { FunctionName: "applySettings" })),
        };
        await exec(2, { NavigationRequestId: 99, Text: remote });
        await observe(e => e.NavigationRequestId === 99 && e.Kind === 7);
        await observe(e => e.Kind === 5 && e.MessageName === "remote-ready");
        output.remoteMessage = await exec(1);
        output.remoteCall = await error(exec(10, { FunctionName: "applySettings" }));
        await exec(3, { NavigationRequestId: 98, Text: "<title>Promise source</title>" });
        await observe(e => e.NavigationRequestId === 98 && e.Kind === 2);
        const pending = error(exec(8, { Text: "new Promise(resolve => setTimeout(() => resolve(1), 400))" }));
        await exec(3, { NavigationRequestId: 100, Text: "<title>overwritten</title>" });
        await exec(2, { NavigationRequestId: 101, Text: appPage });
        const obsolete = await observe(e => e.NavigationRequestId === 100 && e.Kind === 3);
        await observe(e => e.NavigationRequestId === 101 && e.Kind === 2);
        await observe(e => e.Kind === 8);
        const active = await exec(1);
        const appDocument = native.element.contentDocument;
        const input = appDocument.querySelector("input");
        input.focus();
        input.value = "retained text";
        native.element.style.display = "none";
        native.element.style.display = "";
        const retained = native.element.contentDocument === appDocument &&
          native.element.contentDocument.querySelector("input").value === "retained text";
        const anchor = await exec(8, { Text: "location.hash = 'content'; undefined" });
        const afterAnchor = await exec(1);
        const endOnClose = error(exec(8, { Text: "new Promise(resolve => setTimeout(resolve, 500))" }));
        native.dispose();
        return { ...output, initial, active, obsolete, anchor, afterAnchor, retained,
          retiredEvaluation: await pending, disposedEvaluation: await endOnClose };
      } finally {
        native.dispose();
      }
    }, { appPage: origin + "/webview/index.html", remote: remote + "/allowed" });
    assert.equal(adapter.nullValue.Json, "null");
    assert.equal(adapter.undefinedValue.IsUndefined, true);
    assert.equal(adapter.array.Json, '[1,{"v":"two"}]');
    assert.equal(adapter.primitive.Json, "true");
    assert.equal(adapter.exception, 5);
    assert.equal(adapter.serialization, 8);
    assert.equal(adapter.promiseUnsupported, 2);
    assert.equal(adapter.promiseRejected, 5);
    assert.equal(adapter.promiseValue.Json, "4");
    assert.equal(adapter.beforeBridge, 0);
    assert.equal(adapter.remoteMessage.NavigationStateKnown, false);
    assert.equal(adapter.remoteMessage.Url, null);
    assert.equal(adapter.remoteCall, 2);
    assert.equal(adapter.obsolete.FailureCode, 4);
    assert.ok(adapter.active.DocumentGeneration > adapter.initial.DocumentGeneration);
    assert.equal(adapter.anchor.DocumentGeneration, adapter.afterAnchor.DocumentGeneration);
    assert.ok(adapter.retained);
    assert.equal(adapter.retiredEvaluation, 4);
    assert.equal(adapter.disposedEvaluation, 1);
    return { remoteShown: true, blockedUnverified: true, pageBridge: true, evaluateMatrix: true, retainedInput: true };
  } finally {
    await new Promise(done => { external.closeAllConnections(); external.close(done); });
  }
}
