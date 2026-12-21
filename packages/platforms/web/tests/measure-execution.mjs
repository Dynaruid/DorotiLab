import assert from "node:assert/strict";
import { mkdtemp, readFile, readdir, rm, stat, writeFile } from "node:fs/promises";
import { join, resolve } from "node:path";
import { cpus, platform, release, tmpdir, totalmem } from "node:os";
import { chromium, expect } from "@playwright/test";
import { immutableCacheControl, productionCacheControl, startPublishServers } from "./serve-publish.mjs";
// node measure-execution.mjs <before-wwwroot> <after-wwwroot> <output.json> [headless|hardware]
//   [--cache=none|production] [--network=loopback,rtt150] [--repeats=3] [--modes=threaded,compatible]
//   [--compare-interpret]
// --modes=threaded compares two single-mode (threaded) publishes.
// --compare-interpret: an AOT-range experiment; the two builds may differ only
// in provenance.interpretAssemblies.
const positional = process.argv.slice(2).filter(value => !value.startsWith("--"));
const flags = Object.fromEntries(process.argv.slice(2).filter(value => value.startsWith("--"))
  .map(value => { const [key, ...rest] = value.slice(2).split("="); return [key, rest.join("=") || "true"]; }));
const [beforeRoot, afterRoot, output, gpuMode = "headless"] = positional;
assert.ok(["headless", "hardware"].includes(gpuMode), "GPU mode must be headless or hardware.");
const launchArgs = gpuMode === "hardware" ? ["--use-angle=d3d11", "--disable-software-rasterizer"] : ["--enable-unsafe-swiftshader"];
assert.ok(beforeRoot && afterRoot && output, "Pass before-wwwroot, after-wwwroot and output.json. Runs three repeats of three cache cells per mode.");
const cacheMode = flags.cache ?? "none";
assert.ok(["none", "production"].includes(cacheMode), "--cache must be none or production.");
// RTT 150 ms is applied to both directions' round trip by DevTools: latency is
// added once per request. 10 Mbps both ways. Applies to Worker fetches as well.
const networkProfiles = { loopback: null, rtt150: { offline: false, latency: 150, downloadThroughput: 10e6 / 8, uploadThroughput: 10e6 / 8 } };
const networks = (flags.network ?? "loopback").split(",");
assert.ok(networks.length && networks.every(name => name in networkProfiles), "--network must list loopback and/or rtt150.");
const repeats = Number(flags.repeats ?? 3);
assert.ok(Number.isSafeInteger(repeats) && repeats > 0, "--repeats must be a positive integer.");
const cacheCells = ["fresh-browser", "same-page-reload", "new-page"];
const modes = (flags.modes ?? "threaded,compatible").split(",");
assert.ok(modes.length && modes.every(mode => mode === "threaded" || mode === "compatible") && new Set(modes).size === modes.length,
  "--modes must list threaded and/or compatible.");
const variantOrder = modes.flatMap(mode => [`before-${mode}`, `after-${mode}`]);
const roots = [resolve(beforeRoot), resolve(afterRoot)];
const manifests = await Promise.all(roots.map(root => readFile(resolve(root, "doroti.runtime-profile.json"), "utf8").then(JSON.parse)));
for (const field of ["runtimeContract", "runtimeVersion"])
  assert.deepEqual(manifests[0][field], manifests[1][field], `Cannot compare different ${field}.`);
const comparisonProvenance = manifests.map(({ provenance: value }) => ({
  ...Object.fromEntries(["sdk", "targetFramework", "runtimeFlavor", "runtimePack", "configuration", "aot", "simd", "interpretWidgetTree",
    ...(flags["compare-interpret"] ? [] : ["interpretAssemblies"])].map(key => [key, value[key] ?? ""])),
  // Older manifests recorded the Emscripten tool version in emscriptenPack.
  emscriptenVersion: value.emscriptenVersion || (/^[36]\./.test(value.emscriptenPack) ? value.emscriptenPack : ""),
}));
assert.ok(comparisonProvenance.every(value => value.emscriptenVersion), "Emscripten version must be recorded.");
assert.deepEqual(comparisonProvenance[0], comparisonProvenance[1], "Cannot compare different compiler/runtime/application settings.");
const fixtures = await Promise.all(roots.map(root => startPublishServers(root, { cache: cacheMode })));
const percentile = (values, fraction) => values.length ? [...values].sort((a, b) => a - b)[Math.min(values.length - 1, Math.ceil(values.length * fraction) - 1)] : null;
const summary = values => ({ count: values.length, p50: percentile(values, .5), p95: percentile(values, .95) });
const round = value => value === null || value === undefined ? null : Math.round(value * 10) / 10;
const servedPath = url => decodeURIComponent(new URL(url, "http://localhost").pathname).replace(/^\/(?:demo\/)?/, "");
const results = [];
try {
  // Finish native builds before this command: concurrent compiler load invalidates comparisons.
  for (let repeat = 0; repeat < repeats; repeat++) for (const network of networks) {
    const order = variantOrder;
    const variants = [...order.slice(repeat % order.length), ...order.slice(0, repeat % order.length)];
    for (const variant of variants) {
      const index = variant.startsWith("before") ? 0 : 1;
      const mode = variant.endsWith("compatible") ? "compatible" : "threaded";
      // A persistent profile keeps the disk HTTP cache and the compiled-code
      // cache that a returning visitor's new tab would use.
      const profileDirectory = await mkdtemp(join(tmpdir(), "doroti-measure-"));
      const context = await chromium.launchPersistentContext(profileDirectory, { args: launchArgs, viewport: { width: 1180, height: 760 } });
      try {
        const browser = context.browser();
        const session = await browser.newBrowserCDPSession();
        const { gpu: systemGpu } = await session.send("SystemInfo.getInfo");
        await session.detach();
        const adapter = systemGpu.auxAttributes?.glRenderer ?? "";
        if (gpuMode === "hardware") assert.ok(adapter && !/swiftshader|llvmpipe|software|basic render/i.test(adapter),
          "A hardware run requires an identified hardware WebGL renderer: " + adapter);
        let sample;
        const preparePage = async page => {
          page.on("pageerror", error => sample.errors.push(String(error)));
          page.on("console", message => { if (message.type() === "error") sample.errors.push(message.text()); });
          page.on("request", request => { sample.pending.add(request); sample.requests.push(request); });
          page.on("requestfinished", request => {
            sample.pending.delete(request);
            sample.sizes.push(request.sizes().then(sizes => ({ url: request.url(), ...sizes })));
          });
          page.on("requestfailed", request => { sample.pending.delete(request); sample.errors.push(`Request failed: ${request.url()}`); });
          if (networkProfiles[network]) {
            const cdp = await context.newCDPSession(page);
            await cdp.send("Network.enable");
            await cdp.send("Network.emulateNetworkConditions", networkProfiles[network]);
          }
          return page;
        };
        // The historical host reads diagnostics from the live query string.
        // Apply the same URL-only instrumentation to both releases so Router
        // path replacement cannot turn off the baseline's commit markers.
        await context.addInitScript(() => {
          for (const method of ["pushState", "replaceState"]) {
            const original = history[method];
            history[method] = function(state, title, url) {
              if (url !== null && url !== undefined) {
                const target = new URL(url, location.href);
                for (const key of ["dorotiFrameCost", "dorotiInputMarkers", "dorotiRenderer", "dorotiExecutionMode"]) {
                  const value = new URL(location.href).searchParams.get(key);
                  if (value !== null) target.searchParams.set(key, value);
                }
                url = target.href;
              }
              return original.call(this, state, title, url);
            };
          }
          // Splash visibility: the frame after #doroti-splash first exists,
          // whether the HTML carries it or the loader creates it.
          const observer = new MutationObserver(() => {
            if (!document.getElementById("doroti-splash")) return;
            observer.disconnect();
            requestAnimationFrame(() => { globalThis.__dorotiSplashVisibleAt = performance.now(); });
          });
          observer.observe(document, { childList: true, subtree: true });
        });
        let page = await preparePage(context.pages()[0] ?? await context.newPage());
        const address = fixtures[index].addresses.find(value => value.isolated === (mode === "threaded")).url;
        for (const cache of cacheCells) {
          sample = { errors: [], pending: new Set(), requests: [], sizes: [] };
          const logStart = fixtures[index].log.length;
          console.log(JSON.stringify({ stage: "sample-start", variant, network, repeat: repeat + 1, cache }));
          const url = `${address}/?dorotiExecutionMode=${mode}&dorotiRenderer=worker-direct-webgl&dorotiFrameCost=1&dorotiInputMarkers=1`;
          if (cache === "same-page-reload") await page.reload();
          else {
            if (cache === "new-page") { await page.close(); page = await preparePage(await context.newPage()); }
            await page.goto(url);
          }
          try {
            await page.waitForFunction(() => document.documentElement.dataset.dorotiBootstrapStage === "failed" ||
              (!!document.querySelector('[data-doroti-worker-runtime="ready"]') &&
                !!document.querySelector("[data-doroti-first-frame-at]")), null, { timeout: 180000 });
            assert.equal(await page.evaluate(() => document.documentElement.dataset.dorotiBootstrapStage === "failed"), false);
          } catch (error) {
            const state = await page.evaluate(() => ({ url: location.href, root: { ...document.documentElement.dataset },
              host: { ...document.querySelector("[data-doroti-host-id]")?.dataset } }));
            throw new Error(`Startup failed for ${variant}/${network}/${cache}: ${JSON.stringify({ state, errors: sample.errors })}`, { cause: error });
          }
          // Startup window: frames during the first 3 s after the first frame.
          const startup = await page.evaluate(async () => {
            const first = Number(document.querySelector("[data-doroti-first-frame-at]").dataset.dorotiFirstFrameAt);
            const wait = first + 3000 - performance.now();
            if (wait > 0) await new Promise(done => setTimeout(done, wait));
            const cost = await globalThis.__dorotiFrameCost("capture");
            const module = await import(new URL("./_content/Doroti.Host.Web/doroti.web.js", document.baseURI));
            const commits = JSON.parse(module.captureResizeTrace(1)).filter(frame => frame.phase === "front-commit")
              .map(frame => frame.timestampMicroseconds / 1000);
            return { first, timeOrigin: performance.timeOrigin, paints: cost.rows.filter(row => row[0] === 3).map(row => [row[3], row[4]]),
              dropped: cost.dropped, commits, splash: globalThis.__dorotiSplashVisibleAt ?? null,
              firstContentfulPaint: performance.getEntriesByName("first-contentful-paint")[0]?.startTime ?? null };
          });
          const startupEnd = startup.first + 3000;
          const startupCommits = startup.commits.filter(time => time >= startup.first - 1 && time <= startupEnd);
          const startupPaints = startup.paints.map(([start, end]) => [start - startup.timeOrigin, end - startup.timeOrigin])
            .filter(([start]) => start >= startup.first - 1 && start <= startupEnd);
          const intervalStart = await page.evaluate(async () => { await globalThis.__dorotiFrameCost("reset"); return performance.now(); });
          await page.locator("#doroti-surface").click({ position: { x: 400, y: 400 } });
          for (let input = 0; input < 12; input++) {
            await page.mouse.wheel(0, input < 6 ? 90 : -90);
            await page.evaluate(() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done))));
          }
          await expect.poll(() => page.evaluate(async () => {
            const module = await import(new URL("./_content/Doroti.Host.Web/doroti.web.js", document.baseURI));
            const sequence = JSON.parse(globalThis.__dorotiResizeDiagnostics.snapshot(1)).inputSequence;
            return Number.isSafeInteger(sequence) && JSON.parse(module.captureResizeTrace(1))
              .some(frame => frame.phase === "front-commit" && frame.inputSequence >= sequence);
          }), { timeout: 30000 }).toBe(true);
          const capture = await page.evaluate(async () => {
            const cost = await globalThis.__dorotiFrameCost("finish");
            const host = document.querySelector("[data-doroti-first-frame-at]");
            const module = await import(new URL("./_content/Doroti.Host.Web/doroti.web.js", document.baseURI));
            return { cost, startup: Number(host.dataset.dorotiFirstFrameAt), ready: Number(host.dataset.dorotiRuntimeReadyAt),
              commits: JSON.parse(module.captureResizeTrace(1)), gpu: JSON.parse(globalThis.__dorotiResizeDiagnostics.snapshot(1)).gpu, timeOrigin: performance.timeOrigin,
              };
          });
          const paints = capture.cost.trace.rows.filter(row => row[0] === 3 && row[5] >= 0);
          const inputRows = capture.cost.trace.rows.filter(row => row[0] === 2 && row[5] > 0);
          const commits = capture.commits.filter(row => row.phase === "front-commit" && row.timestampMicroseconds / 1000 >= intervalStart);
          const transfers = capture.cost.trace.rows.filter(row => row[0] === 6);
          const waits = capture.cost.trace.rows.filter(row => row[0] === 7);
          const requests = capture.cost.trace.rows.filter(row => row[0] === 9);
          const acknowledgments = capture.cost.mainInput?.rows ?? [];
          const requestsById = new Map(requests.map(row => [row[1], row]));
          const commitsById = new Map(commits.map(frame => [frame.requestId, frame]));
          const rasterWaits = [], commitWaits = [];
          for (const paint of paints) {
            const request = requestsById.get(paint[1]), commit = commitsById.get(paint[1]);
            if (request) rasterWaits.push(paint[3] - request[3]);
            if (commit) commitWaits.push(commit.timestampMicroseconds / 1000 + capture.timeOrigin - paint[4]);
          }
          if (index === 1) {
            assert.equal(transfers.length, inputRows.length, "Capture every candidate input handoff.");
            assert.equal(capture.cost.mainInput.dropped, 0);
            assert.ok(transfers.every(row => row[3] >= row[5] && row[4] >= row[3] - 1));
          }
          const latency = inputRows.flatMap(input => {
            const commit = commits.find(frame => frame.inputSequence >= input[2] && frame.timestampMicroseconds / 1000 + capture.timeOrigin >= input[5]);
            return commit ? [commit.timestampMicroseconds / 1000 + capture.timeOrigin - input[5]] : [];
          });
          assert.ok(capture.startup > 0 && capture.ready > 0, "Require actual first-frame and runtime-ready timestamps.");
          assert.ok(paints.length > 0 && inputRows.length > 0 && commits.length > 1, "Timing capture must contain real paints, input and canvas commits.");
          assert.equal(latency.length, inputRows.length, "Every admitted input must reach a causal canvas commit before capture.");
          assert.ok(latency.every(value => Number.isFinite(value) && value >= 0), "Input latency clocks must agree.");
          assert.equal(capture.cost.trace.dropped, 0, "Dropped trace records invalidate timing comparisons.");
          assert.ok(capture.cost.after.managed.managedHeapBytes > 0 && capture.cost.after.wasmBytes > 0);
          await expect.poll(() => sample.pending.size, { timeout: 15000 }).toBe(0);
          const network_ = await Promise.all(sample.sizes);
          // An auto publish serves each mode's runtime under runtimes/<mode>/; a single-mode publish at the root.
          const frameworkPath = manifests[index].variants ? `/runtimes/${mode}/_framework/` : "/_framework/";
          assert.ok(sample.requests.some(request => request.url().includes(frameworkPath) && request.url().endsWith(".wasm")),
            "The selected runtime's Worker-owned downloads must be observed.");
          assert.deepEqual(sample.errors, [], "Browser errors invalidate the performance sample.");
          const served = fixtures[index].log.slice(logStart);
          const immutableServed = served.filter(entry => productionCacheControl(servedPath(entry.path)) === immutableCacheControl);
          const nativeWasm = sample.requests.find(request => /\/dotnet\.native\.[^/]*\.wasm$/.test(new URL(request.url()).pathname));
          const nativeWasmStart = nativeWasm ? nativeWasm.timing().startTime : -1;
          results.push({ variant, network, repeat: repeat + 1, cache, browser: browser.version(), adapter, firstFrameMs: capture.startup,
            runtimeReadyMs: capture.ready, inputToCommitMs: summary(latency), unmatchedInputs: inputRows.length - latency.length,
            nativeWasmRequestStartMs: nativeWasmStart > 0 ? round(nativeWasmStart - startup.timeOrigin) : null,
            splashVisibleMs: round(startup.splash), firstContentfulPaintMs: round(startup.firstContentfulPaint),
            startupFrames: { windowMs: 3000, commits: startupCommits.length,
              commitIntervalMs: summary(startupCommits.slice(1).map((time, at) => round(time - startupCommits[at]))),
              maxCommitIntervalMs: startupCommits.length > 1 ? round(Math.max(...startupCommits.slice(1).map((time, at) => time - startupCommits[at]))) : null,
              paintMs: summary(startupPaints.map(([start, end]) => round(end - start))),
              maxPaintMs: startupPaints.length ? round(Math.max(...startupPaints.map(([start, end]) => end - start))) : null,
              traceDropped: startup.dropped },
            browserRequests: sample.requests.length, serverRequests: served.length,
            notModified: served.filter(entry => entry.status === 304).length,
            fingerprintedServerRequests: immutableServed.length,
            fingerprintedNotModified: immutableServed.filter(entry => entry.status === 304).length,
            managedPaintMs: summary(paints.map(row => row[4] - row[3])),
            commitIntervalMs: summary(commits.slice(1).map((row, index) => (row.timestampMicroseconds - commits[index].timestampMicroseconds) / 1000)),
            mainToWorkerQueueMs: summary(inputRows.map(row => row[3] - row[5])),
            admissionWaitMs: summary(transfers.map(row => row[3] - row[5])),
            workerDeliveryMs: summary(transfers.map(row => row[4] - row[3])),
            workerDispatchWaitMs: summary(waits.map(row => row[4] - row[3])),
            requestToPaintStartMs: summary(rasterWaits),
            paintEndToCommitMs: summary(commitWaits),
            ackDeliveryMs: summary(acknowledgments.map(row => row[4] - row[3])),
            inputDispatchMs: summary(inputRows.map(row => row[4] - row[3])),
            managedHeapBytes: capture.cost.after.managed.managedHeapBytes, wasmBytes: capture.cost.after.wasmBytes,
            transferBytes: network_.reduce((bytes, row) => bytes + row.responseHeadersSize + row.responseBodySize, 0),
            encodedBytes: network_.reduce((bytes, row) => bytes + row.responseBodySize, 0),
            traceDropped: capture.cost.trace.dropped, gpu: capture.gpu,
            evidence: { inputRows, transfers, waits, acknowledgments, requests, paints, commits, network: network_,
              served: served.map(({ path, status, bytes }) => ({ path, status, bytes })) } });
          await writeFile(resolve(output + ".partial.json"), JSON.stringify({ status: "partial", results }, null, 2));
          const row = results.at(-1);
          console.log(JSON.stringify({ stage: "sample-complete", variant, network, repeat: repeat + 1, cache, samples: results.length,
            firstFrameMs: round(row.firstFrameMs), nativeWasmRequestStartMs: row.nativeWasmRequestStartMs, serverRequests: row.serverRequests,
            notModified: row.notModified, fingerprintedServerRequests: row.fingerprintedServerRequests, transferBytes: row.transferBytes }));
        }
      } finally { await context.close(); await rm(profileDirectory, { recursive: true, force: true, maxRetries: 5 }); }
    }
  }
  async function treeSize(root) {
    let bytes = 0;
    for (const entry of await readdir(root, { withFileTypes: true })) bytes += entry.isDirectory() ? await treeSize(resolve(root, entry.name)) : (await stat(resolve(root, entry.name))).size;
    return bytes;
  }
  const regressions = [];
  const regressionMode = modes.includes("threaded") ? "threaded" : modes[0];
  for (const network of networks) for (const cache of cacheCells) {
    for (const [metric, select] of [["firstFrameMs", row => row.firstFrameMs], ["inputToCommitP95Ms", row => row.inputToCommitMs.p95],
      ["managedPaintP95Ms", row => row.managedPaintMs.p95], ["commitIntervalP95Ms", row => row.commitIntervalMs.p95]]) {
      const before = percentile(results.filter(row => row.variant === `before-${regressionMode}` && row.network === network && row.cache === cache).map(select), .5);
      const after = percentile(results.filter(row => row.variant === `after-${regressionMode}` && row.network === network && row.cache === cache).map(select), .5);
      assert.ok(Number.isFinite(before) && before > 0 && Number.isFinite(after) && after >= 0, `Missing ${network}/${cache}/${metric} samples.`);
      const changePercent = (after - before) / before * 100;
      regressions.push({ mode: regressionMode, network, cache, metric, before, after, changePercent, thresholdPercent: 10, reviewRequired: after > before * 1.1 });
    }
  }
  const cells = [];
  for (const network of networks) for (const cache of cacheCells) for (const variant of variantOrder) {
    const rows = results.filter(row => row.network === network && row.cache === cache && row.variant === variant);
    const median = select => round(percentile(rows.map(select).filter(value => value !== null && value !== undefined), .5));
    cells.push({ network, cache, variant, runs: rows.length, firstFrameMs: median(row => row.firstFrameMs), runtimeReadyMs: median(row => row.runtimeReadyMs),
      nativeWasmRequestStartMs: median(row => row.nativeWasmRequestStartMs), splashVisibleMs: median(row => row.splashVisibleMs),
      firstContentfulPaintMs: median(row => row.firstContentfulPaintMs), browserRequests: median(row => row.browserRequests),
      serverRequests: median(row => row.serverRequests), notModified: median(row => row.notModified),
      fingerprintedServerRequests: median(row => row.fingerprintedServerRequests), transferBytes: median(row => row.transferBytes),
      startupMaxCommitIntervalMs: median(row => row.startupFrames.maxCommitIntervalMs), startupMaxPaintMs: median(row => row.startupFrames.maxPaintMs),
      startupCommitIntervalP95Ms: median(row => row.startupFrames.commitIntervalMs.p95), inputToCommitP95Ms: median(row => row.inputToCommitMs.p95) });
  }
  const publishTimings = await Promise.all(roots.map(async (root, index) => {
    let receipt;
    try { receipt = JSON.parse(await readFile(resolve(root, "..", "..", "qualification.json"), "utf8")); }
    catch (error) { if (error.code === "ENOENT") return { status: "not-recorded" }; throw error; }
    assert.equal(receipt.status, "passed"); assert.equal(receipt.buildId, manifests[index].buildId);
    return { status: "recorded", elapsedMilliseconds: receipt.elapsedMilliseconds, generationReused: receipt.generationReused };
  }));
  const compatibleTargets = { scope: "provisional loopback/headless desktop budget; not a device SLA",
    inputToCommitP95Ms: 100, freshBrowserFirstFrameMs: 10000, reloadFirstFrameMs: 5000,
    results: results.filter(row => row.variant === "after-compatible" && row.network === "loopback").map(row => ({ repeat: row.repeat, cache: row.cache,
      met: row.inputToCommitMs.p95 <= 100 && row.firstFrameMs <= (row.cache === "fresh-browser" ? 10000 : 5000) })) };
  const report = { conditions: { repeats, renderer: "worker-direct-webgl", viewport: "1180x760", headless: true,
    gpu: gpuMode === "hardware" ? "D3D11 hardware required" : "SwiftShader allowed",
    cache: cacheMode === "production"
      ? "Server applies the deployment rule: fingerprinted _framework immutable, runtime profile no-store, everything else no-cache with ETag/304."
      : "HTTP no-store on every response.",
    cacheCells: { "fresh-browser": "new persistent browser profile, first navigation",
      "same-page-reload": "reload of the same page (renderer may retain compiled modules)",
      "new-page": "same profile, the page closed and the URL opened in a new page (HTTP disk cache and code cache)" },
    networks: Object.fromEntries(networks.map(name => [name, networkProfiles[name] ? "DevTools Network.emulateNetworkConditions RTT 150 ms, 10 Mbps down/up (applies to Worker fetches)" : "loopback, no emulation"])),
    startupWindow: "Canvas commits and managed paints that start within 3 s after data-doroti-first-frame-at.",
    nativeWasmRequestStart: "Playwright request start of dotnet.native.*.wasm relative to the document's performance.timeOrigin (main thread or Worker).",
    splashVisible: "requestAnimationFrame after #doroti-splash first exists, page clock.",
    instrumentation: "Both builds capture ingress, managed dispatch, paint and commit. The candidate additionally timestamps post, receipt, ACK and present request. Preserve diagnostic URL options across router replacement and drain to the last causal commit.",
    transfer: "Playwright completed-request encoded response bodies plus response headers, including Worker requests and navigation; excludes request/TLS framing bytes.",
    serverRequests: "Requests that reached the test server (cache hits excluded), with 304 counts; fingerprinted counts use the deployment immutable rule.",
    order: "Rotate the before/after variants of each mode across repeats; networks run in sequence inside each repeat.",
    modes,
    publishTimingComparison: "Not qualified without identical fresh/cached build conditions; missing historical receipts remain not-recorded.",
    displayedLatency: "not measured", hardwareGpuObserved: gpuMode === "hardware",
    hardwarePerformanceAcceptance: gpuMode === "hardware" && compatibleTargets.results.every(row => row.met) && !regressions.some(row => row.reviewRequired),
    machine: { platform: platform(), release: release(), cpu: cpus()[0]?.model, logicalCpus: cpus().length, totalMemoryBytes: totalmem() },
    comparisonProvenance: comparisonProvenance[0], provenance: manifests.map(value => value.provenance),
    legacyProvenance: "Missing old wasmSdkPack/monoTargetsPack fields remain unknown; compare recorded compiler/runtime axes only." },
    roots, buildIds: manifests.map(value => value.buildId), publishBytes: await Promise.all(roots.map(treeSize)), publishTimings, regressions, compatibleTargets,
    regressionReviewRequired: regressions.some(value => value.reviewRequired), cells, results };
  await writeFile(resolve(output), JSON.stringify(report, null, 2));
  for (const cell of cells) console.log(JSON.stringify(cell));
  console.log(JSON.stringify({ measurement: "complete", hardwarePerformanceAcceptance: report.conditions.hardwarePerformanceAcceptance,
    compatibleBudgetMet: compatibleTargets.results.every(value => value.met), regressionReviewRequired: report.regressionReviewRequired }));
} finally { await Promise.all(fixtures.map(fixture => fixture.close())); }
