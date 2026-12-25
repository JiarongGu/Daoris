// Draws the gallery's states in one headless Microsoft Edge and says what became of each frame, for the captures (`capture.ts`) and their test.
// The gallery is built once, kept in memory and served by this process. Served module by module, each frame loaded the whole page again, which was nine tenths of
// a run. A build also holds one moment of the sources, so an edit cannot reload a page under its check.
// Edge is spoken to over a pipe (the DevTools protocol) and ends when the pipe does, so it cannot outlive this process, however this process ends.
import { spawn } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readdirSync, rmSync, writeFileSync } from "node:fs";
import { rm } from "node:fs/promises";
import { createServer, type Server } from "node:http";
import type { AddressInfo } from "node:net";
import { dirname, extname, join } from "node:path";
import type { Readable, Writable } from "node:stream";
import { killHolding, killTree } from "../../tools/timed.mjs";
import { frameAddress, height, type Frame } from "./src/gallery/frames.ts";

/// The files of a page by their path; a `Map` is one.
export type Site = { get(path: string): string | Uint8Array | undefined };
/// One state in one frame, with a picture of it where a file is named.
export type Shot = { id: string; frame: Frame; file?: string };
export type Visit = {
  missed: { shot: Shot; why: string }[];   // drawn wrong, failed its check or gave no answer
  unfinished: Shot[]; ended?: string;      // what an early end left undone, and why it ended
  left?: string;                           // the run's own folder, when it could not be cleared
};

export const scratch = join(import.meta.dirname, "..", "..", "_fixtures", "gallery");
const startMs = 30_000;   // Edge's deadline to answer, and a window's to open
const closeMs = 10_000;   // Edge's deadline to end once asked
/// Frames drawn at once, each in its own window of the one Edge. A frame waits for the next picture for much of its time, so five keep between five and six
/// processors at work. Others test on the same machine.
export const together = 5;
const stuckStates = 3;    // this many different states without an answer is a fault of the run, not of a state

// Before the page's own scripts: React reports each commit to this hook, which the checks listen on (the dev server's refresh puts one there), and a script that
// fails while it loads says so, where the page would otherwise never say anything.
const before = `globalThis.__REACT_DEVTOOLS_GLOBAL_HOOK__ = { renderers: new Map(), supportsFiber: true, inject: () => 1, onCommitFiberRoot() {}, onCommitFiberUnmount() {} };
addEventListener("error", ({ message }) => { const said = document.documentElement.dataset; said.fault ??= message; said.fixtureState ??= "error"; });`;

/// The gallery with the React that ships, in a handful of files. React's development build took about a third of a run's processor time. It warns on a console
/// that nobody reads here. It also stops a component that writes to its own props or style, which a check no longer sees. Names are kept for what a check says.
export async function buildGallery(): Promise<Site> {
  process.env.NODE_ENV = "production";
  const { build } = await import("vite"), root = join(import.meta.dirname, "src");
  const made = await build({
    configFile: join(import.meta.dirname, "vite.config.ts"), root, logLevel: "error",
    build: { write: false, minify: false, target: "esnext", reportCompressedSize: false, rollupOptions: { input: join(root, "gallery.html") } },
    plugins: [{
      name: "gallery-checks",
      transformIndexHtml: { order: "pre", handler: () => [
        { tag: "script", children: before, injectTo: "head-prepend" },
        { tag: "script", attrs: { type: "module" }, children: `import { checks } from "/gallery/interactions.ts"; globalThis.galleryChecks = checks;`, injectTo: "body" },
      ] },
    }],
  });
  return new Map([made].flat().flatMap((one) => ("output" in one ? one.output : [])).map((file) => [file.fileName, file.type === "chunk" ? file.code : file.source]));
}

/// One scene drawn without the gallery round it: the file that draws it and holds its checks.
export async function buildScene(file: string): Promise<Site> {
  const { build } = await import("vite"), { components } = await import("./vite.config.ts");
  const made = await build({
    configFile: false, root: join(import.meta.dirname, "src"), mode: "development", logLevel: "error", resolve: components,
    build: { write: false, minify: false, target: "esnext", cssCodeSplit: false, reportCompressedSize: false, rollupOptions: {
      input: join(import.meta.dirname, file),
      output: { inlineDynamicImports: true, entryFileNames: "scene.js", assetFileNames: (asset) => asset.names[0]?.endsWith(".css") ? "scene.css" : "[name][extname]" } } },
  });
  const files = [made].flat().flatMap((one) => ("output" in one ? one.output : []));
  const html = `<!doctype html><html lang="en"><link rel="stylesheet" href="scene.css"><body><div id="root"></div><script type="module" src="scene.js"></script></body></html>`;
  return new Map([["gallery.html", html], ...files.map((file) => [file.fileName, file.type === "chunk" ? file.code : file.source] as const)]);
}

const types: Record<string, string> = { ".html": "text/html", ".js": "text/javascript", ".css": "text/css", ".svg": "image/svg+xml" };
const serve = (site: Site) => new Promise<Server>((done, fail) => {
  const server = createServer((request, response) => {
    const path = new URL(request.url!, "http://page").pathname.slice(1), body = site.get(path);
    response.writeHead(body === undefined ? 404 : 200, { "content-type": types[extname(path)] ?? "application/octet-stream", "cache-control": "max-age=86400" }).end(body);
  }).on("error", fail).listen(0, "127.0.0.1", () => done(server));
});

class Late extends Error {}

/// The work's answer, unless its deadline or the end of the run comes first.
async function within<T>(ms: number, work: () => Promise<T>, stop?: AbortSignal, otherwise = "no answer"): Promise<T> {
  stop?.throwIfAborted();
  let timer: NodeJS.Timeout | undefined, stopped = () => {};
  const cut = new Promise<never>((_, fail) => {
    timer = setTimeout(() => fail(new Late(`${otherwise} within ${ms / 1000} s`)), ms);
    stopped = () => fail(stop!.reason);
    stop?.addEventListener("abort", stopped);
  });
  try { return await Promise.race([work(), cut]); }
  finally { clearTimeout(timer); stop?.removeEventListener("abort", stopped); }
}

function installed(): string {
  const places = [process.env["ProgramFiles(x86)"], process.env.ProgramFiles, process.env.LOCALAPPDATA].flatMap((root) => (root ? [join(root, "Microsoft", "Edge", "Application", "msedge.exe")] : []));
  const found = places.find((place) => existsSync(place));
  if (!found) throw new Error(`Microsoft Edge is at none of its standard places: ${places.join(", ")}`);
  return found;
}

type Message = { id?: number; result?: Record<string, any>; error?: { message: string }; method?: string; params?: any; sessionId?: string };

/// One Edge on a profile of its own. Without `--edge-skip-compat-layer-relaunch` its launcher can hand over to a browser that is no child of ours and has no pipe.
function openEdge(profile: string, halt: AbortController) {
  const child = spawn(installed(), ["--headless", "--disable-gpu", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync",
    "--disable-background-networking", "--disable-component-update", "--force-device-scale-factor=1", "--edge-skip-compat-layer-relaunch", "--remote-debugging-pipe",
    `--user-data-dir=${profile}`, "about:blank"], { stdio: ["ignore", "ignore", "ignore", "pipe", "pipe"], windowsHide: true });
  const to = child.stdio[3] as Writable, from = child.stdio[4] as Readable;
  let asked = false;
  const gone = new Promise<void>((done) => {
    const end = (why: string) => { if (!asked) halt.abort(new Error(why)); done(); };
    child.on("error", (fault) => end(`Edge did not start: ${fault.message}`)).on("exit", (code) => end(`Edge ended by itself with code ${code}`));
  });
  const waiting = new Map<number, (message: Message) => void>(), listening = new Set<(message: Message) => void>();
  let said = "", next = 0;
  for (const end of [to, from]) end.on("error", () => {});   // the pipe breaks as Edge ends, which its exit says
  from.setEncoding("utf8").on("data", (chunk: string) => {
    const messages = (said + chunk).split("\0");
    said = messages.pop()!;
    for (const text of messages) {
      const message: Message = JSON.parse(text);
      if (message.id !== undefined) waiting.get(message.id)?.(message);
      else for (const hear of [...listening]) hear(message);
    }
  });
  const send = (method: string, params: object = {}, sessionId?: string) => new Promise<Record<string, any>>((done, fail) => {
    const id = ++next;
    waiting.set(id, (reply) => { waiting.delete(id); if (reply.error) fail(new Error(`${method}: ${reply.error.message}`)); else done(reply.result ?? {}); });
    to.write(JSON.stringify({ id, method, params, sessionId }) + "\0");
  });
  const on = (method: string, sessionId: string, act: (params: any) => void) => {
    const hear = (message: Message) => { if (message.method === method && message.sessionId === sessionId) act(message.params); };
    listening.add(hear);
    return () => { listening.delete(hear); };
  };
  const once = (method: string, sessionId: string) => new Promise<void>((done) => { const off = on(method, sessionId, () => { off(); done(); }); });
  /// Ends the browser, whose exit is the proof. One that ended by itself or will not end leaves whatever still holds this run's own profile, and that ends here.
  const close = async () => {
    asked = true;
    const running = child.exitCode === null && child.signalCode === null && child.pid !== undefined;
    if (running) {
      send("Browser.close").catch(() => {});
      if (await within(closeMs, () => gone).then(() => true, () => false)) return;
      killTree(child.pid);
    }
    killHolding(profile);   // by the path alone: a relaunched Edge puts quotes round it
  };
  return { send, on, once, close };
}
type Edge = ReturnType<typeof openEdge>;

async function openWindow(edge: Edge) {
  const { targetId } = await edge.send("Target.createTarget", { url: "about:blank", newWindow: true });
  const { sessionId } = await edge.send("Target.attachToTarget", { targetId, flatten: true });
  await edge.send("Page.enable", {}, sessionId);
  await edge.send("Emulation.setEmulatedMedia", { features: [{ name: "prefers-reduced-motion", value: "reduce" }] }, sessionId);
  // A check can have the browser itself type or compose: `askBrowser("[method, params]")`, answered by `browser-did` with what went wrong. An event a script makes
  // runs all its listeners in one go, where a real one lets what waits run between them.
  await edge.send("Runtime.enable", {}, sessionId);   // without it a page opened later has no binding
  await edge.send("Runtime.addBinding", { name: "askBrowser" }, sessionId);
  edge.on("Runtime.bindingCalled", sessionId, ({ payload }) => {
    const [method, params] = JSON.parse(payload), answer = (fault = "") => edge.send("Runtime.evaluate", { expression: `dispatchEvent(new CustomEvent("browser-did", { detail: ${JSON.stringify(fault)} }))` }, sessionId);
    edge.send(method, params, sessionId).then(() => answer(), (fault: Error) => answer(fault.message)).catch(() => {});
  });
  return { targetId, sessionId };
}

// Resolves as soon as the page says of its fixture that it is ready, with nothing, or failed, with why.
const drawn = `new Promise((done) => {
  const root = document.documentElement, said = () => {
    if (root.dataset.fixtureState === "ready") done("");
    else if (root.dataset.fixtureState) requestAnimationFrame(() => done(root.dataset.fault || document.body.innerText || root.dataset.fixtureState));
  };
  new MutationObserver(said).observe(root, { attributes: true });
  said();
})`;

/// One state at its frame's size, still: drawn, pictured where asked, then put through its own check.
async function show(edge: Edge, sessionId: string, origin: string, { id, frame, file }: Shot): Promise<void> {
  if (file) { mkdirSync(dirname(file), { recursive: true }); rmSync(file, { force: true }); }
  await edge.send("Emulation.setDeviceMetricsOverride", { width: frame.width, height, deviceScaleFactor: 1, mobile: false }, sessionId);
  const loaded = edge.once("Page.loadEventFired", sessionId);
  const { errorText } = await edge.send("Page.navigate", { url: origin + frameAddress(id, frame) }, sessionId);
  if (errorText) throw new Error(`the page did not open: ${errorText}`);
  await loaded;
  const { result } = await edge.send("Runtime.evaluate", { expression: drawn, awaitPromise: true, returnByValue: true }, sessionId);
  if (result.value !== "") throw new Error(`the page said error: ${result.value}`);
  if (file) writeFileSync(file, Buffer.from((await edge.send("Page.captureScreenshot", { format: "png" }, sessionId)).data, "base64"));
  const expression = `(async () => { await galleryChecks[${JSON.stringify(id)}]?.(); })()`;
  const { exceptionDetails } = await edge.send("Runtime.evaluate", { expression, awaitPromise: true }, sessionId);
  if (exceptionDetails) throw new Error(exceptionDetails.exception?.description ?? id + " check failed.");
}

/// The folders of runs whose process is gone. One that was killed outright could not clear its own.
function abandoned(folder: string): string[] {
  const alive = (pid: number) => { try { return process.kill(pid, 0); } catch (fault) { return (fault as NodeJS.ErrnoException).code === "EPERM"; } };
  return readdirSync(folder).filter((name) => { const pid = name.match(/^\.run-(\d+)-/)?.[1]; return pid && !alive(Number(pid)); }).map((name) => join(folder, name));
}

/// Shows each shot and answers what became of it. It always comes back: a frame that gives no answer costs its own time and its window, `halt` ends the run from
/// outside, and Edge ending by itself or several states without an answer end it from inside. Everything it started has ended when it answers.
export async function visit(site: Site, shots: Shot[], { halt = new AbortController(), shotMs = 20_000, folder = scratch } = {}): Promise<Visit> {
  const stop = halt.signal, queue = [...shots], answered = new Set<Shot>(), stuck = new Set<string>(), missed: Visit["missed"] = [];
  mkdirSync(folder, { recursive: true });
  const run = mkdtempSync(join(folder, `.run-${process.pid}-`));
  let server: Server | undefined, edge: Edge | undefined;
  try {
    stop.throwIfAborted();
    server = await serve(site);
    const origin = `http://127.0.0.1:${(server.address() as AddressInfo).port}/`, browser = edge = openEdge(join(run, "edge"), halt);
    // A browser that was brought down can still answer for a frame as it goes, and a deadline can pass before its end is heard. So a fault is a frame's own
    // only where the browser is still there after it.
    const there = async (fault: Error) => { await within(startMs, () => browser.send("Browser.getVersion"), stop, "Edge gave no word"); return fault; };
    const opened = () => within(startMs, () => openWindow(browser), stop, "Edge opened no window");
    await Promise.all(Array.from({ length: Math.min(together, shots.length) }, async () => {
      let window = await opened();
      for (let shot = queue.shift(); shot; shot = queue.shift()) {
        const mine = shot, fault = await within(shotMs, () => show(browser, window.sessionId, origin, mine), stop).then(() => undefined, there);
        stop.throwIfAborted();
        answered.add(shot);
        if (fault) missed.push({ shot, why: fault.message });
        if (!(fault instanceof Late)) continue;
        if (stuck.add(shot.id).size === stuckStates) halt.abort(new Error(`${[...stuck].join(", ")} gave no answer within ${shotMs / 1000} s each`));
        // What holds a window would hold the next frame in it too.
        void browser.send("Target.closeTarget", { targetId: window.targetId }).catch(() => {});
        window = await opened();
      }
    }));
  } catch (fault) { halt.abort(fault); }
  const ended = stop.aborted ? (stop.reason as Error).message : undefined;
  await edge?.close();
  server?.close();
  server?.closeAllConnections();
  // Windows can keep a profile's files a moment after Edge has gone.
  const clear = (path: string) => rm(path, { recursive: true, force: true, maxRetries: 8 });
  await Promise.all(abandoned(folder).map((path) => clear(path).catch(() => {})));
  const left = await clear(run).then(() => undefined, (fault: Error) => `${run}: ${fault.message}`);
  return { missed, unfinished: shots.filter((shot) => !answered.has(shot)), ended, left };
}
