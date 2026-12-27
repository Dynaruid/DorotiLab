// Steady-state frame pacing in Lapidary (DorotiGemApp): dragging the stone,
// letting it settle, turning a page and opening Controls.
// node measure-gem-motion.mjs <gem-wwwroot> <output.json> [--renderer=worker-direct-webgl|worker-direct-webgpu]
//   [--mode=threaded|compatible] [--profile=<dir>] [--headed] [--seconds=3] [--repeats=2] [--shot=<png>] [--dpr=1]
//   [--warmup=8000] [--x= --y=] [--query=] [--series] [--channel=chrome|msedge]
// --channel runs an installed browser: the bundled Chromium may lack what WebGPU needs.
// One browser profile is used for all repeats, and the first pass is thrown
// away, so that programs are linked and caches are warm. A frame is the
// framework's animation callback; a paint is the Worker's managed raster
// including the native Skia flush. Gaps are between consecutive paint ends.
import assert from "node:assert/strict";
import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { tmpdir } from "node:os";
import { chromium } from "@playwright/test";
import { startPublishServers } from "./serve-publish.mjs";
const positional = process.argv.slice(2).filter(value => !value.startsWith("--"));
const flags = Object.fromEntries(process.argv.slice(2).filter(value => value.startsWith("--"))
  .map(value => { const [key, ...rest] = value.slice(2).split("="); return [key, rest.join("=") || "true"]; }));
const [root, output] = positional;
assert.ok(root && output, "Pass the Gem wwwroot and output.json.");
const renderer = flags.renderer ?? "worker-direct-webgl";
const mode = flags.mode ?? "threaded";
const seconds = Number(flags.seconds ?? 3);
const repeats = Number(flags.repeats ?? 2);
const viewport = { width: 1180, height: 760 };
const fixture = await startPublishServers(resolve(root), { cache: "production" });
const address = fixture.addresses.find(value => value.isolated === (mode === "threaded")).url;
const url = `${address}/?dorotiExecutionMode=${mode}&dorotiRenderer=${renderer}&dorotiFrameCost=1${flags.query ? "&" + flags.query : ""}`;
const round = value => Math.round(value * 10) / 10;
const quantile = (sorted, q) => sorted.length ? sorted[Math.min(sorted.length - 1, Math.floor(q * sorted.length))] : null;
function spread(values) {
  const sorted = [...values].sort((a, b) => a - b);
  return sorted.length ? { median: round(quantile(sorted, .5)), p95: round(quantile(sorted, .95)), max: round(sorted.at(-1)) } : null;
}

async function measure(page, action, settleMs) {
  await page.evaluate(() => globalThis.__dorotiFrameCost("reset"));
  const started = await page.evaluate(() => performance.timeOrigin + performance.now());
  await action();
  if (settleMs) await page.waitForTimeout(settleMs);
  const { after, trace } = await page.evaluate(() => globalThis.__dorotiFrameCost("finish"));
  assert.equal(trace.dropped, 0, "Frame cost ring overflowed.");
  const rows = trace.rows.filter(row => row[3] >= started - 1);
  const frames = rows.filter(row => row[0] === 1), paints = rows.filter(row => row[0] === 3), inputs = rows.filter(row => row[0] === 2);
  const ends = paints.map(row => row[4]).sort((a, b) => a - b);
  const gaps = ends.slice(1).map((end, index) => end - ends[index]);
  const span = ends.length > 1 ? ends.at(-1) - ends[0] : 0;
  // Input waits from the main thread's event to the paint that first shows it.
  const latency = [];
  for (const paint of paints) {
    const input = inputs.filter(row => row[1] <= paint[2]).at(-1);
    if (input && input[5] > 0) latency.push(paint[4] - input[5]);
  }
  return {
    frames: frames.length, paints: paints.length, fps: span ? round((ends.length - 1) * 1000 / span) : null,
    frameMs: spread(frames.map(row => row[4] - row[3])), paintMs: spread(paints.map(row => row[4] - row[3])),
    gapMs: spread(gaps), gapsOver25Ms: gaps.filter(value => value > 25).length, gapsOver50Ms: gaps.filter(value => value > 50).length,
    inputs: inputs.length, inputMs: spread(inputs.map(row => row[4] - row[3])), inputToPaintMs: spread(latency),
    allocatedBytesPerPaint: paints.length ? Math.round(after.managed.ownerAllocatedBytes / paints.length) : null,
    gc: after.managed.gcCollections, webgl: after.webgl && { peakInFlight: after.webgl.peakInFlight,
      maxCapacityWaitMs: round(after.webgl.maxCapacityWaitMs), synchronizations: after.webgl.synchronizations },
    // --series: every frame and paint as [start since the scene began, duration], in ms.
    ...(flags.series ? { frameSeries: frames.map(row => [round(row[3] - started), round(row[4] - row[3])]),
      paintSeries: paints.map(row => [round(row[3] - started), round(row[4] - row[3])]) } : {}),
  };
}

async function scenes(page, stone) {
  const result = {};
  // Focus the reading scene without touching the stone (lower left desk).
  await page.mouse.click(40, viewport.height - 40);
  await page.waitForTimeout(500);
  result.idle = await measure(page, async () => {}, 1000);
  result.drag = await measure(page, async () => {
    await page.mouse.move(stone.x, stone.y);
    await page.mouse.down();
    const started = performance.now();
    // A slow figure of eight over the right-hand page, one move every 8 ms or so.
    for (let t = 0; (t = performance.now() - started) < seconds * 1000;) {
      const a = t / 1000 * 2.2;
      await page.mouse.move(stone.x - 90 + 90 * Math.cos(a), stone.y + 70 * Math.sin(2 * a));
      await page.waitForTimeout(4);
    }
    await page.mouse.up();
  }, 0);
  result.settle = await measure(page, async () => {}, 2000);
  result.pageTurn = await measure(page, () => page.keyboard.press("PageDown"), 2000);
  result.pageTurnBack = await measure(page, () => page.keyboard.press("PageUp"), 2000);
  const controls = { x: viewport.width - 74, y: 26 };
  result.controlsOpen = await measure(page, () => page.mouse.click(controls.x, controls.y), 2000);
  result.controlsClose = await measure(page, () => page.keyboard.press("Escape"), 2000);
  await page.keyboard.press("Home");
  await page.waitForTimeout(1500);
  return result;
}

const ownProfile = !flags.profile;
const profile = flags.profile ? resolve(flags.profile) : await mkdtemp(join(tmpdir(), "doroti-gem-motion-"));
const results = [];
let adapter = "", version = "";
try {
  const context = await chromium.launchPersistentContext(profile, {
    args: ["--use-angle=d3d11", "--disable-software-rasterizer", "--enable-unsafe-webgpu"], viewport, headless: !flags.headed,
    deviceScaleFactor: Number(flags.dpr ?? 1), ...(flags.channel ? { channel: flags.channel } : {}),
  });
  try {
    const session = await context.browser().newBrowserCDPSession();
    adapter = (await session.send("SystemInfo.getInfo")).gpu.auxAttributes?.glRenderer ?? "";
    version = context.browser().version();
    await session.detach();
    assert.ok(adapter && !/swiftshader|llvmpipe|software|basic render/i.test(adapter), "Hardware GPU required: " + adapter);
    const page = context.pages()[0] ?? await context.newPage();
    const errors = [];
    page.on("pageerror", error => errors.push(String(error)));
    page.on("console", message => { if (message.type() === "error") errors.push(message.text()); });
    await page.goto(url);
    await page.waitForFunction(() => document.documentElement.dataset.dorotiBootstrapStage === "failed" ||
      !!document.querySelector("[data-doroti-first-frame-at]"), null, { timeout: 180000 });
    assert.notEqual(await page.evaluate(() => document.documentElement.dataset.dorotiBootstrapStage), "failed", JSON.stringify(errors));
    // The stone's program links in the background on a first visit.
    await page.waitForTimeout(Number(flags.warmup ?? 8000));
    // The stone rests on the right-hand page, a little above the middle.
    const stone = { x: Number(flags.x ?? Math.round(viewport.width * .735)), y: Number(flags.y ?? Math.round(viewport.height * .52)) };
    if (flags.shot) await page.screenshot({ path: resolve(flags.shot) });
    for (let repeat = 0; repeat <= repeats; repeat++) {
      const result = await scenes(page, stone);
      if (repeat === 0) continue; // warm-up pass
      results.push({ repeat, ...result });
      console.log(JSON.stringify({ repeat, ...Object.fromEntries(Object.entries(result).map(([name, scene]) =>
        [name, { fps: scene.fps, paints: scene.paints, paint: scene.paintMs?.median, frame: scene.frameMs?.median,
          gapP95: scene.gapMs?.p95, gapMax: scene.gapMs?.max, over25: scene.gapsOver25Ms, latency: scene.inputToPaintMs?.median }])) }));
    }
    if (flags.shot) await page.screenshot({ path: resolve(flags.shot).replace(/\.png$/, "-end.png") });
    assert.deepEqual(errors, [], "Browser errors invalidate the sample.");
  } finally { await context.close(); if (ownProfile) await rm(profile, { recursive: true, force: true, maxRetries: 5 }); }
  await writeFile(resolve(output), JSON.stringify({ conditions: { app: "DorotiGemApp", renderer, execution: mode, viewport,
    dpr: Number(flags.dpr ?? 1), adapter, browser: version, headed: !!flags.headed, dragSeconds: seconds,
    scenes: "frame = framework animation callback; paint = Worker managed paint incl. native Skia flush; gap = between paint ends" },
    root: resolve(root), results }, null, 2));
} finally { await fixture.close(); }
