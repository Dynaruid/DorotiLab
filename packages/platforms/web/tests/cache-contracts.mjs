// Deployment cache contract: node cache-contracts.mjs <published-wwwroot>
// Every boot resource must fall under the immutable rule, the rule must agree
// with the SDK's own endpoint manifest (single publish), and the production
// test server must answer with the rule, ETags and 304s.
import assert from "node:assert/strict";
import { readFile, readdir, access } from "node:fs/promises";
import { dirname, resolve } from "node:path";
import { immutableCacheControl, productionCacheControl, startPublishServers } from "./serve-publish.mjs";
assert.ok(process.argv[2], "Pass a published wwwroot (single or auto).");
const root = resolve(process.argv[2]);
const exists = path => access(path).then(() => true, () => false);
const manifest = JSON.parse(await readFile(resolve(root, "doroti.runtime-profile.json"), "utf8"));
const runtimes = manifest.schemaVersion === 2
  ? Object.entries(manifest.variants).map(([mode, variant]) => ({ mode, loader: variant.loaderUrl }))
  : [{ mode: manifest.threads ? "threaded" : "compatible", loader: await singleLoader() }];
async function singleLoader() {
  const html = await readFile(resolve(root, "index.html"), "utf8");
  const map = /<script\b[^>]*type\s*=\s*["']importmap["'][^>]*>(.*?)<\/script>/is.exec(html);
  const mapped = map && JSON.parse(map[1]).imports?.["./_framework/dotnet.js"];
  return (mapped ?? "./_framework/dotnet.js").replace(/^\.\//, "");
}

let checked = 0;
for (const { mode, loader } of runtimes) {
  assert.equal(productionCacheControl(loader), immutableCacheControl, `${mode} loader must be fingerprinted: ${loader}`);
  const framework = dirname(loader);
  const source = await readFile(resolve(root, loader), "utf8");
  const boot = /\/\*json-start\*\/(.*?)\/\*json-end\*\//s.exec(source);
  assert.ok(boot, `Missing inline boot resources in ${loader}.`);
  const names = [];
  const walk = (value, culture) => {
    if (Array.isArray(value)) value.forEach(item => walk(item, culture));
    else if (value && typeof value === "object") {
      if (typeof value.name === "string") names.push((culture ? culture + "/" : "") + value.name.replace(/^\.\//, ""));
      for (const [key, child] of Object.entries(value)) if (key !== "name") walk(child, culture);
    }
  };
  for (const [group, value] of Object.entries(JSON.parse(boot[1]).resources)) {
    if (group === "satelliteResources") for (const [culture, items] of Object.entries(value ?? {})) walk(items, culture);
    else walk(value);
  }
  assert.ok(names.length > 4, `${mode} boot resources were not found.`);
  for (const name of names) {
    const relative = `${framework}/${name}`.replace(/\/\.\//g, "/");
    // Initializer modules outside _framework are application content.
    if (!relative.startsWith(framework + "/") || name.startsWith("../")) continue;
    assert.ok(await exists(resolve(root, relative)), `${mode} boot resource is missing: ${relative}`);
    assert.equal(productionCacheControl(relative), immutableCacheControl, `${mode} boot resource is not immutable: ${relative}`);
    checked++;
  }
}

// Single publish: the SDK declares its own cache policy for every endpoint.
// Physical _framework files must receive the same immutable/revalidate split.
let manifestRoutes = 0;
if (manifest.schemaVersion !== 2) {
  const publish = dirname(root);
  const endpointsFile = (await readdir(publish)).find(name => name.endsWith(".staticwebassets.endpoints.json"));
  assert.ok(endpointsFile, "Single publish must keep the SDK endpoint manifest beside wwwroot.");
  const { Endpoints } = JSON.parse(await readFile(resolve(publish, endpointsFile), "utf8"));
  for (const endpoint of Endpoints) {
    if (!endpoint.Route.startsWith("_framework/") || endpoint.Selectors?.length) continue;
    if (!(await exists(resolve(root, endpoint.Route)))) continue;
    const declared = endpoint.ResponseHeaders.find(header => header.Name === "Cache-Control")?.Value ?? "";
    assert.equal(productionCacheControl(endpoint.Route) === immutableCacheControl, declared.includes("immutable"),
      `Cache rule disagrees with the SDK for ${endpoint.Route} (${declared}).`);
    manifestRoutes++;
  }
  assert.ok(manifestRoutes > 4, "No SDK _framework endpoints were compared.");
}

const fixture = await startPublishServers(root, { cache: "production" });
try {
  for (const address of fixture.addresses) {
    const { loader } = runtimes.find(runtime => runtime.mode === (address.isolated ? "threaded" : "compatible")) ?? runtimes[0];
    const expectations = [["/", "no-cache"], ["/deep/route", "no-cache"], ["/doroti.runtime-profile.json", "no-store"],
      ["/doroti_bootstrap.js", "no-cache"], ["/_content/Doroti.Host.Web/doroti.loader.js", "no-cache"], [`/${loader}`, immutableCacheControl]];
    for (const [path, cacheControl] of expectations) {
      const response = await fetch(address.url + path, { headers: { "Accept-Encoding": "br, gzip" } });
      await response.arrayBuffer();
      assert.equal(response.status, 200, path);
      assert.equal(response.headers.get("Cache-Control"), cacheControl, path);
      if (cacheControl === "no-store") { assert.equal(response.headers.get("ETag"), null); continue; }
      const etag = response.headers.get("ETag");
      assert.ok(etag, `Missing ETag: ${path}`);
      const again = await fetch(address.url + path, { headers: { "Accept-Encoding": "br, gzip", "If-None-Match": etag } });
      assert.equal(again.status, 304, `Revalidation failed: ${path}`);
      assert.equal(again.headers.get("Cache-Control"), cacheControl);
      assert.equal(again.headers.get("Cross-Origin-Embedder-Policy"), address.isolated ? "require-corp" : null);
    }
  }
} finally { await fixture.close(); }
console.log(`PASS ${runtimes.map(runtime => runtime.mode).join("+")}: ${checked} boot resources immutable; ` +
  (manifest.schemaVersion === 2 ? "auto publish (no SDK endpoint manifest after merge)" : `${manifestRoutes} SDK _framework endpoints agree`) +
  "; production server headers, ETags and 304s.");
