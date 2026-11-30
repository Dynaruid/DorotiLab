import assert from "node:assert/strict";
import { mkdir, writeFile } from "node:fs/promises";
import { cpus, release } from "node:os";
import { join } from "node:path";
import { chromium, expect } from "@playwright/test";
import { startPublishServers } from "./serve-publish.mjs";

const [root, output] = process.argv.slice(2);
assert.ok(root && output, "Usage: node measure-webview-composition.mjs <wwwroot> <output-dir>");
await mkdir(output, { recursive: true });
const fixture = await startPublishServers(root);
const origin = fixture.addresses.find(item => !item.isolated).url;
const hardware = process.argv.includes("--hardware");
const browser = await chromium.launch(hardware ? { channel: "chrome", args: ["--enable-gpu", "--use-angle=d3d11"] } :
  { args: ["--enable-unsafe-swiftshader", "--use-angle=swiftshader"] });
const frameTime = 1000 / 60;
const rasterBudget = 64 * 1024 * 1024;
const viewport = { width: 1180, height: 760 };
const p95 = values => values.length ? [...values].sort((a, b) => a - b)[Math.ceil(values.length * .95) - 1] : null;
const timings = rows => {
  const keys = ["bytes", "bitmapBytes", "residentBytes", "cpuDrawMs", "rgbaMs", "gpuDrawAndSubmitMs", "captureMs", "domMs", "reused", "cpuSlices", "bitmapSlices"];
  return Object.fromEntries(keys.map(key => [key, p95(rows.map(row => row[key]))]));
};
const wait = milliseconds => new Promise(done => setTimeout(done, milliseconds));
const results = [];

async function startMeasurement(page) {
  await page.evaluate(() => {
    const root = document.querySelector("[data-doroti-host]");
    const counters = { raf: [], commits: [], rows: [], last: root.dataset.dorotiPlatformFrame };
    const observer = new MutationObserver(() => {
      const next = root.dataset.dorotiPlatformFrame;
      if (next !== counters.last) {
        counters.last = next;
        counters.commits.push(performance.now());
        if (root.dataset.dorotiPlatformMetrics)
          counters.rows.push(JSON.parse(root.dataset.dorotiPlatformMetrics));
      }
    });
    observer.observe(root, { attributes: true, attributeFilter: ["data-doroti-platform-metrics"] });
    let raf = requestAnimationFrame(function append(time) {
      counters.raf.push(time);
      raf = requestAnimationFrame(append);
    });
    window.endCompositionMeasurement = () => {
      cancelAnimationFrame(raf);
      observer.disconnect();
      return counters;
    };
  });
}

async function measure(page, name, input) {
  await startMeasurement(page);
  await input();
  await wait(180);
  const result = await page.evaluate(() => window.endCompositionMeasurement());
  const intervals = samples => samples.slice(1).map((time, i) => time - samples[i]);
  const peakResidentBytes = Math.max(0, ...result.rows.map(row => row.residentBytes));
  assert.ok(peakResidentBytes <= rasterBudget, "The frame exceeded the raster budget.");
  return { workload: name, raf: result.raf.length, commits: result.commits.length,
    rafIntervalP95Ms: p95(intervals(result.raf)), commitIntervalP95Ms: p95(intervals(result.commits)),
    peakResidentBytes, perFrameP95: timings(result.rows) };
}

async function visualDiff(page, before, after) {
  return page.evaluate(async buffers => {
    const canvases = [];
    for (const buffer of buffers) {
      const image = await createImageBitmap(await (await fetch("data:image/png;base64," + buffer)).blob());
      const canvas = new OffscreenCanvas(image.width, image.height);
      const context = canvas.getContext("2d");
      context.drawImage(image, 0, 0);
      canvases.push(context.getImageData(0, 0, image.width, image.height).data);
      image.close();
    }
    const [a, b] = canvases;
    let changed = 0, count = 0, maximum = 0;
    for (let i = 0; i < a.length; i += 4) {
      const delta = Math.max(...[0, 1, 2].map(offset => Math.abs(a[i + offset] - b[i + offset])));
      if (delta > 8) changed++;
      maximum = Math.max(maximum, delta);
      count++;
    }
    return { pixels: count, pixelsChangedAbove8: changed, fractionChangedAbove8: changed / count, maxChannelDelta: maximum };
  }, [before.toString("base64"), after.toString("base64")]);
}

try {
  const environment = await browser.newPage({ viewport });
  const renderer = await environment.evaluate(() => {
    const gl = document.createElement("canvas").getContext("webgl2");
    const info = gl?.getExtension("WEBGL_debug_renderer_info");
    return info ? gl.getParameter(info.UNMASKED_RENDERER_WEBGL) : gl?.getParameter(gl.RENDERER);
  });
  await environment.close();
  let buildId;
  for (const count of [0, 1, 4]) {
    const screenshots = new Map();
    for (const path of count === 1 ? ["bitmap", "rgba"] : ["rgba", "bitmap"]) {
      const context = await browser.newContext({ viewport, deviceScaleFactor: 1 });
      try {
        const page = await context.newPage();
        await page.route("https://www.youtube.com/**", route =>
          route.fulfill({ contentType: "text/html", body: "<!doctype html><title>Static media fixture</title>" }));
        const errors = [];
        page.on("pageerror", error => errors.push(String(error)));
        await page.goto(origin + "/?dorotiSample=webview&dorotiRenderer=worker-direct-webgl&dorotiResizeDiagnostics=1" +
          "&dorotiWebRasterBenchmark=" + path + "&dorotiWebViewCount=" + count);
        await page.waitForFunction(() => document.querySelector('[data-doroti-worker-runtime="ready"]') &&
          document.querySelector("[data-doroti-first-frame-at]"), null, { timeout: 120000 });
        const iframes = page.locator("[data-doroti-platform-view] iframe");
        await expect(iframes).toHaveCount(count, { timeout: 30000 });
        if (count) {
          await Promise.all(Array.from({ length: count }, (_, index) =>
            iframes.nth(index).contentFrame().getByRole("heading", { name: "Web content inside Doroti" }).waitFor()));
          await expect(page.getByRole("button", { name: "Read title with JS" })).toBeEnabled();
          const input = iframes.first().contentFrame().getByRole("textbox", { name: "Native text input" });
          await input.fill("Composition input");
          await expect(input).toBeFocused();
          await expect(input).toHaveValue("Composition input");
          await input.fill("Doroti WebView input");
          await input.blur();
          await input.evaluate(node => node.ownerDocument.defaultView.scrollTo(0, 0));
        }
        buildId ??= await page.evaluate(() => document.documentElement.dataset.dorotiBuildId);
        const actual = await page.evaluate(async () =>
          (await import(new URL("./_content/Doroti.Host.Web/doroti.web.js", document.baseURI))).getDorotiRuntimeState());
        const panel = page.locator('[aria-label="Floating panel"]');
        await panel.waitFor({ timeout: 30_000 });
        const panelBounds = await panel.boundingBox();
        await wait(320);
        const screen = await page.screenshot({ animations: "disabled" });
        screenshots.set(path, screen);
        await writeFile(join(output, count + "-" + path + ".png"), screen);

        const workloads = [];
        workloads.push(await measure(page, "idle", () => wait(830)));
        workloads.push(await measure(page, "scroll", async () => {
          await page.mouse.move(panelBounds.x + 55, panelBounds.y + 92);
          for (let i = 0; i < 16; i++) {
            await page.mouse.wheel(0, i < 8 ? 45 : -45);
            await wait(frameTime * 2);
          }
        }));
        workloads.push(await measure(page, "resize", async () => {
          for (let i = 0; i < 8; i++) {
            await page.setViewportSize({ width: i % 2 ? viewport.width : viewport.width + 24, height: viewport.height });
            await wait(85);
          }
        }));
        workloads.push(await measure(page, "panel", async () => {
          const start = await panel.boundingBox();
          const anchor = { x: start.x + 24, y: start.y + start.height / 2 };
          await page.mouse.move(anchor.x, anchor.y);
          await page.mouse.down();
          for (let i = 1; i <= 20; i++) {
            await page.mouse.move(anchor.x + i * 9, anchor.y + i * 3);
            await wait(frameTime * 2);
          }
          await page.mouse.up();
          await expect.poll(async () => (await panel.boundingBox()).x).toBeGreaterThan(start.x + 50);
        }));
        assert.deepEqual(errors, []);
        assert.ok(workloads.find(row => row.workload === "scroll").commits > 0, "The scroll workload did not change composition.");
        if (count && path === "bitmap") assert.ok(workloads.some(row => row.perFrameP95.bitmapSlices > 0), "No GPU raster slices captured.");
        if (count && path === "rgba") assert.ok(workloads.some(row => row.perFrameP95.cpuSlices > 0), "No fresh CPU raster slices uploaded.");
        results.push({ count, path, actual, workloads });
        console.log(JSON.stringify({ count, path, workloads }));
        if (screenshots.size === 2) {
          const appearance = await visualDiff(page, screenshots.get("rgba"), screenshots.get("bitmap"));
          results.push({ count, appearance });
          console.log(JSON.stringify({ count, appearance }));
        }
        await page.evaluate(() => dispatchEvent(new Event("pagehide")));
        await page.waitForFunction(() => document.querySelector('[data-doroti-worker-runtime="disposed"]'));
        await expect(page.locator("[data-doroti-platform-view]")).toHaveCount(0);
      } finally {
        await context.close();
      }
    }
  }
  await writeFile(join(output, "composition.json"), JSON.stringify({
    browser: browser.version(), hardwareRequested: hardware, renderer, buildId,
    executionMode: "compatible", rendererPolicy: "worker-direct-webgl",
    host: { release: release(), cpu: cpus()[0]?.model }, viewport, deviceScaleFactor: 1,
    interpretation: "One bounded pass per combination. rAF and DOM commits are timing signals. ImageBitmap bytes are nominal GPU pixel storage.",
    results
  }, null, 2));
} finally {
  await browser.close();
  await fixture.close();
}
