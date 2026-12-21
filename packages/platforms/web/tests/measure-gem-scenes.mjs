// First-use frame cost in Lapidary (DorotiGemApp), threaded WebGL.
// node measure-gem-scenes.mjs <gem-wwwroot> <output.json> [headless|hardware] [--repeats=3]
// Each repeat opens a new browser profile (cold GPU program cache), runs the
// scenes, then opens the same URL in a new page of that profile (warm). Each
// scene runs twice: a first-use cost shows as a long paint only the first time.
import assert from "node:assert/strict";
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { tmpdir } from "node:os";
import { chromium } from "@playwright/test";
import { startPublishServers } from "./serve-publish.mjs";
const positional = process.argv.slice(2).filter(value => !value.startsWith("--"));
const flags = Object.fromEntries(process.argv.slice(2).filter(value => value.startsWith("--"))
  .map(value => { const [key, ...rest] = value.slice(2).split("="); return [key, rest.join("=") || "true"]; }));
const [root, output, gpuMode = "hardware"] = positional;
assert.ok(root && output, "Pass the Gem wwwroot and output.json.");
assert.ok(["headless", "hardware"].includes(gpuMode));
const launchArgs = gpuMode === "hardware" ? ["--use-angle=d3d11", "--disable-software-rasterizer"] : ["--enable-unsafe-swiftshader"];
const repeats = Number(flags.repeats ?? 3);
const viewport = { width: 1180, height: 760 };
const fixture = await startPublishServers(resolve(root), { cache: "production" });
const address = fixture.addresses.find(value => value.isolated).url;
const url = `${address}/?dorotiExecutionMode=threaded&dorotiRenderer=worker-direct-webgl&dorotiFrameCost=1`;
const round = value => Math.round(value * 10) / 10;
const results = [];
let adapter = "", version = "";

async function frames(page, action, settleMs) {
  await page.evaluate(() => globalThis.__dorotiFrameCost("reset"));
  const started = await page.evaluate(() => performance.timeOrigin + performance.now());
  await action();
  await page.waitForTimeout(settleMs);
  const cost = await page.evaluate(() => globalThis.__dorotiFrameCost("capture"));
  const paints = cost.rows.filter(row => row[0] === 3 && row[3] >= started - 1).map(row => row[4] - row[3]);
  const ends = cost.rows.filter(row => row[0] === 3 && row[3] >= started - 1).map(row => row[4]).sort((a, b) => a - b);
  const gaps = ends.slice(1).map((end, index) => end - ends[index]);
  assert.equal(cost.dropped, 0, "Frame cost ring overflowed.");
  return { paints: paints.length, maxPaintMs: paints.length ? round(Math.max(...paints)) : null,
    paintsOver33Ms: paints.filter(value => value > 33).length, maxPaintGapMs: gaps.length ? round(Math.max(...gaps)) : null,
    paintMs: paints.map(round) };
}

async function scenes(page, cache) {
  const errors = [];
  page.on("pageerror", error => errors.push(String(error)));
  page.on("console", message => { if (message.type() === "error") errors.push(message.text()); });
  await page.goto(url);
  await page.waitForFunction(() => document.documentElement.dataset.dorotiBootstrapStage === "failed" ||
    !!document.querySelector("[data-doroti-first-frame-at]"), null, { timeout: 180000 });
  assert.notEqual(await page.evaluate(() => document.documentElement.dataset.dorotiBootstrapStage), "failed", JSON.stringify(errors));
  // First stone display: paints from the first frame through 3 s.
  const startup = await page.evaluate(async () => {
    const first = Number(document.querySelector("[data-doroti-first-frame-at]").dataset.dorotiFirstFrameAt);
    const wait = first + 3000 - performance.now();
    if (wait > 0) await new Promise(done => setTimeout(done, wait));
    const cost = await globalThis.__dorotiFrameCost("capture");
    const firstEpoch = performance.timeOrigin + first;
    return { firstFrameMs: first, paints: cost.rows.filter(row => row[0] === 3 && row[4] >= firstEpoch - 1000 && row[3] <= firstEpoch + 3000)
      .map(row => row[4] - row[3]) };
  });
  const result = { cache, firstFrameMs: round(startup.firstFrameMs), startup: { paints: startup.paints.length,
    maxPaintMs: startup.paints.length ? round(Math.max(...startup.paints)) : null, paintsOver33Ms: startup.paints.filter(value => value > 33).length,
    paintMs: startup.paints.map(round) } };
  // Focus the reading scene without touching the stone (lower left desk).
  await page.mouse.click(40, viewport.height - 40);
  result.pageTurn1 = await frames(page, () => page.keyboard.press("PageDown"), 2000);
  result.pageTurn2 = await frames(page, () => page.keyboard.press("PageDown"), 2000);
  const controls = { x: viewport.width - 74, y: 26 };
  result.controlsOpen1 = await frames(page, () => page.mouse.click(controls.x, controls.y), 2000);
  await frames(page, () => page.keyboard.press("Escape"), 1500);
  result.controlsOpen2 = await frames(page, () => page.mouse.click(controls.x, controls.y), 2000);
  result.errors = errors;
  assert.deepEqual(errors, [], "Browser errors invalidate the sample.");
  return result;
}

try {
  for (let repeat = 1; repeat <= repeats; repeat++) {
    const profile = await mkdtemp(join(tmpdir(), "doroti-gem-"));
    const context = await chromium.launchPersistentContext(profile, { args: launchArgs, viewport });
    try {
      const session = await context.browser().newBrowserCDPSession();
      adapter = (await session.send("SystemInfo.getInfo")).gpu.auxAttributes?.glRenderer ?? "";
      version = context.browser().version();
      await session.detach();
      if (gpuMode === "hardware") assert.ok(adapter && !/swiftshader|llvmpipe|software|basic render/i.test(adapter), "Hardware WebGL required: " + adapter);
      let page = context.pages()[0] ?? await context.newPage();
      results.push({ repeat, ...await scenes(page, "cold-profile") });
      await page.close();
      page = await context.newPage();
      results.push({ repeat, ...await scenes(page, "warm-profile-new-page") });
      console.log(JSON.stringify(results.slice(-2).map(({ repeat, cache, firstFrameMs, startup, pageTurn1, pageTurn2, controlsOpen1, controlsOpen2 }) =>
        ({ repeat, cache, firstFrameMs, startup: startup.maxPaintMs, turn: [pageTurn1.maxPaintMs, pageTurn2.maxPaintMs],
          controls: [controlsOpen1.maxPaintMs, controlsOpen2.maxPaintMs] }))));
    } finally { await context.close(); await rm(profile, { recursive: true, force: true, maxRetries: 5 }); }
  }
  await writeFile(resolve(output), JSON.stringify({ conditions: { app: "DorotiGemApp", renderer: "worker-direct-webgl", execution: "threaded",
    viewport, gpu: gpuMode, adapter, browser: version, cache: "test server production rule",
    scenes: "startup = paints within 3 s after the first frame; each scene twice; paint = Worker managed paint incl. native Skia flush" },
    root: resolve(root), results }, null, 2));
} finally { await fixture.close(); }
