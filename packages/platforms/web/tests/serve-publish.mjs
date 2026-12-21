import { createServer } from "node:http";
import { createHash } from "node:crypto";
import { readFile, stat } from "node:fs/promises";
import { resolve, extname, sep } from "node:path";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";
import { gzip, brotliCompress } from "node:zlib";
const compress = { gzip: promisify(gzip), br: promisify(brotliCompress) };
const mime = { ".html": "text/html", ".js": "application/javascript", ".mjs": "application/javascript", ".wasm": "application/wasm",
  ".json": "application/json", ".css": "text/css", ".svg": "image/svg+xml", ".png": "image/png", ".woff2": "font/woff2" };

// The deployment cache rule shared with the deploy-helper preview server and
// the tunnel nginx configuration. SDK boot assets carry a 10-character content
// fingerprint and are checked with SRI, so they never change under one URL.
export const immutableCacheControl = "public, max-age=31536000, immutable";
const fingerprintedRuntimeAsset = /^(?:runtimes\/[^/]+\/)?_framework\/(?:[^/]+\/)*[^/]*\.[a-z0-9]{10}\.[^/]+$/;
/** Cache-Control for a path relative to the deployment root (no leading slash). */
export function productionCacheControl(relative) {
  if (fingerprintedRuntimeAsset.test(relative)) return immutableCacheControl;
  if (/(?:^|\/)doroti\.runtime-profile\.json$/.test(relative)) return "no-store";
  return "no-cache";
}

/**
 * Serve a published wwwroot on two loopback origins (non-isolated, isolated).
 * cache "none" (default) keeps every response no-store. cache "production"
 * applies productionCacheControl, strong ETags and If-None-Match revalidation.
 * Every response is appended to `log` for request/304 accounting.
 */
export async function startPublishServers(directory, { cache = "none" } = {}) {
  if (cache !== "none" && cache !== "production") throw new Error(`Unknown cache mode '${cache}'.`);
  const root = resolve(directory);
  const servers = [], addresses = [], log = [];
  const etags = new Map();
  const etagFor = async (key, mtimeMs, body) => {
    const cached = etags.get(key);
    if (cached?.mtimeMs === mtimeMs) return cached.etag;
    const etag = `"${createHash("sha256").update(body).digest("base64url").slice(0, 27)}"`;
    etags.set(key, { mtimeMs, etag });
    return etag;
  };
  for (const isolated of [false, true]) {
    const server = createServer(async (request, response) => {
      const entry = { isolated, method: request.method, path: request.url, status: 0, bytes: 0, at: Date.now() };
      log.push(entry);
      if (isolated) {
        response.setHeader("Cross-Origin-Opener-Policy", "same-origin");
        response.setHeader("Cross-Origin-Embedder-Policy", "require-corp");
      }
      const send = (status, headers = {}, body) => {
        entry.status = status; entry.bytes = body?.length ?? 0;
        response.writeHead(status, headers).end(request.method === "HEAD" ? undefined : body);
      };
      try {
        const url = new URL(request.url, "http://localhost");
        const subpath = url.pathname.startsWith("/demo/");
        const relative = decodeURIComponent(subpath ? url.pathname.slice(6) : url.pathname.slice(1));
        let file = resolve(root, relative || "index.html");
        if (!file.startsWith(root + sep)) { send(403); return; }
        const runtimeAsset = /(?:^|\/)(?:runtimes|_framework|_content)(?:\/|$)/.test(relative);
        try {
          if (!(await stat(file)).isFile()) {
            if (runtimeAsset) { send(404); return; }
            file = resolve(root, "index.html");
          }
        } catch (error) {
          if (error.code !== "ENOENT") throw error;
          if (extname(relative) || runtimeAsset) { send(404); return; }
          file = resolve(root, "index.html");
        }
        const served = file.slice(root.length + 1).replaceAll("\\", "/");
        let body = await readFile(file);
        const rewrite = extname(file) === ".html" && subpath;
        if (rewrite) body = Buffer.from(body.toString().replace('<base href="/"', '<base href="/demo/"'));
        const cacheControl = cache === "production" ? productionCacheControl(served) : "no-store";
        const headers = { "Content-Type": mime[extname(file)] ?? "application/octet-stream", "Cache-Control": cacheControl, Vary: "Accept-Encoding" };
        if (url.pathname.startsWith("/__csp__/")) headers["Content-Security-Policy"] = "worker-src 'none'";
        const accepted = request.headers["accept-encoding"] ?? "";
        let encoded = "";
        for (const [encoding, suffix] of [["br", ".br"], ["gzip", ".gz"]]) {
          if (!accepted.split(",").some(value => value.trim().split(";")[0] === encoding)) continue;
          try {
            body = rewrite ? await compress[encoding](body) : await readFile(file + suffix);
            headers["Content-Encoding"] = encoding; encoded = suffix; break;
          } catch (error) { if (error.code !== "ENOENT") throw error; }
        }
        if (cache === "production" && cacheControl !== "no-store") {
          const { mtimeMs } = await stat(file + encoded);
          headers.ETag = await etagFor(`${file}${encoded}|${rewrite}`, mtimeMs, body);
          const match = request.headers["if-none-match"];
          if (match && match.split(",").some(value => value.trim().replace(/^W\//, "") === headers.ETag)) {
            const { "Content-Type": _, "Content-Encoding": __, ...notModified } = headers;
            send(304, notModified);
            return;
          }
        }
        headers["Content-Length"] = body.length;
        send(200, headers, body);
      } catch (error) { console.error(error); send(500); }
    });
    await new Promise((ready, reject) => { server.once("error", reject); server.listen(0, "127.0.0.1", ready); });
    servers.push(server);
    addresses.push({ isolated, url: `http://127.0.0.1:${server.address().port}` });
  }
  return { addresses, log, async close() { await Promise.all(servers.map(server => new Promise(done => { server.closeAllConnections(); server.close(done); }))); } };
}
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const [directory, ...flags] = process.argv.slice(2);
  const cacheFlag = flags.findIndex(value => value === "--cache");
  if (!directory || cacheFlag >= 0 && !flags[cacheFlag + 1])
    throw new Error("Usage: node serve-publish.mjs <published-wwwroot> [--cache none|production]");
  const fixture = await startPublishServers(directory, { cache: cacheFlag >= 0 ? flags[cacheFlag + 1] : "none" });
  fixture.addresses.forEach(address => console.log(JSON.stringify(address)));
}
