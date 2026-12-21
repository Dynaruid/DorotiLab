import assert from "node:assert/strict";
import { chromium, expect } from "@playwright/test";
import { startPublishServers } from "./serve-publish.mjs";

assert.ok(process.argv[2], "Pass DorotiGemApp's threaded published wwwroot directory.");
const fixture = await startPublishServers(process.argv[2]);
const browser = await chromium.launch({
  channel: process.argv.includes("--chrome") ? "chrome" : undefined,
  args: ["--enable-unsafe-swiftshader", "--ignore-gpu-blocklist"],
});
const textures = page => page.evaluate(async () => {
  const { texturesForCanvas } = await import("./_content/Doroti.Host.Web/doroti.web.textures.js");
  return texturesForCanvas().diagnostics();
});
try {
  const url = fixture.addresses.find(entry => entry.isolated).url + "/?dorotiRenderer=worker-direct-webgl";
  const controls = { x: 900, y: 0, width: 160, height: 44 };
  const paper = { x: 180, y: 150, width: 300, height: 200 };
  const stone = { x: 690, y: 300, width: 180, height: 140 };
  let reference;
  for (const scenario of ["normal", "renamed", "Book", "Gem"]) {
    const asset = scenario === "Book" || scenario === "Gem" ? scenario : null;
    const context = await browser.newContext({ viewport: { width: 1067, height: 724 } });
    const warnings = [], errors = [];
    const page = await context.newPage();
    page.on("pageerror", error => errors.push(String(error)));
    page.on("console", message => {
      if (message.type() === "error") errors.push(message.text());
      if (message.text().includes("Doroti WebGL2 effect")) warnings.push(message.text());
    });
    if (scenario === "renamed") {
      // Force the first present request to arrive before texture initialization.
      await context.route(/\/doroti\.raster\.worker\.js(\?|$)/, async route => {
        const response = await route.fetch();
        const source = await response.text();
        const body = source.replace("textures.initializeTextures(",
          "await new Promise(resolve => setTimeout(resolve, 300)); textures.initializeTextures(");
        assert.notEqual(body, source);
        await route.fulfill({ response, body });
      });
    }
    if (scenario !== "normal") {
      // A spelling change preserves the layout. A missing component does not.
      const field = asset === "Book" ? "p_low0_0" : "p_center_0";
      await context.route(/\/doroti\.web\.gpu-effects\.js(\?|$)/, async route => {
        const response = await route.fetch();
        const source = await response.text();
        const change = asset
          ? `key === "fields" ? value.filter(f => f.name !== "${field}") : value`
          : 'key === "name" && value.startsWith("p_") ? "renamed_" + value : value';
        const body = source.replace("JSON.parse(metadata)", `JSON.parse(metadata, (key, value) => ${change})`);
        assert.notEqual(body, source);
        await route.fulfill({ response, body });
      });
    }
    await page.goto(url);
    await page.waitForSelector("[data-doroti-first-frame-at]", { state: "attached", timeout: 120000 });
    assert.equal(await page.evaluate(() => document.documentElement.dataset.dorotiRenderer), "worker-direct-webgl");
    await expect.poll(async () => (await textures(page)).retired, { timeout: 30000 }).toBeGreaterThanOrEqual(2);
    // The app prepares the Gem effect and draws an outline until it is linked.
    // Wait until a draw has tried it and that frame's textures have retired.
    await expect.poll(async () => {
      const stats = await textures(page);
      return [stats.effectsAwaitingDraw, stats.live];
    }, { timeout: 120000 }).toEqual([0, 0]);
    const shot = clip => page.screenshot({ clip });
    if (asset) {
      await expect.poll(() => warnings.length).toBe(1);
      assert.ok(warnings[0].includes(`'${asset}'`) && warnings[0].includes("field mapping"), warnings[0]);
      await expect.poll(async () => (await shot(controls)).equals(reference.controls)).toBe(true);
      if (asset === "Gem") {
        assert.ok((await shot(paper)).equals(reference.paper), "A failed backdrop must preserve the book.");
        assert.ok(!(await shot(stone)).equals(reference.stone), "The failed gem must be absent.");
      } else {
        assert.ok(!(await shot(paper)).equals(reference.paper), "The book effect must be bypassed.");
      }
    } else if (scenario === "renamed") {
      await expect.poll(async () => (await shot(paper)).equals(reference.paper)).toBe(true);
      assert.ok((await shot(stone)).equals(reference.stone), "Renamed vec4 fields preserve both effects.");
    } else {
      reference = { controls: await shot(controls), paper: await shot(paper), stone: await shot(stone) };
    }
    // Opening Controls moves the gem into this part of the page, outside the panel.
    const movedStone = { x: 560, y: 310, width: 115, height: 100 };
    const before = await shot(movedStone);
    const panel = { x: 760, y: 70, width: 270, height: 350 };
    const closed = await shot(panel);
    await page.mouse.click(1010, 25);
    await expect.poll(async () => (await shot(panel)).equals(closed)).toBe(false);
    if (asset === "Book") {
      await expect.poll(async () => (await shot(movedStone)).equals(before)).toBe(false);
    }
    if (scenario === "normal") {
      // The supersampled spread and the stone exceed the former 64 MiB ceiling at
      // this size (73 MB). At 3840 x 2160 the peak is 64.1 MB.
      await page.setViewportSize({ width: 4096, height: 2304 });
      await expect.poll(async () => (await textures(page)).peakGpuBytes, { timeout: 30000 })
        .toBeGreaterThan(64 * 1024 * 1024);
    }
    await expect.poll(async () => {
      const stats = await textures(page);
      return [stats.live, stats.gpuBytes, stats.effectBytes, stats.completions];
    }, { timeout: 30000 }).toEqual([0, 0, 0, 0]);
    assert.equal(warnings.length, asset ? 1 : 0, "Do not repeat the warning on subsequent frames.");
    assert.deepEqual(errors, []);
    console.log("PASS WebGL2", scenario, "frame, Controls and texture retirement");
    await context.close();
  }
} finally {
  await browser.close();
  await fixture.close();
}
