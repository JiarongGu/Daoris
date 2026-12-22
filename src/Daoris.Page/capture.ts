// The gallery's captures: starts the page's dev server on a free port and one Microsoft Edge (headless, from its standard install places, on a profile folder of this run's
// own), opens each fixture in each frame at the frame's size, waits until the page says the fixture is drawn (`data-fixture-state`), and takes its picture over the DevTools
// protocol, under reduced motion so a picture is the still end of every motion. Every process it started ends on every path, Ctrl+C included: Edge through the DevTools
// `Browser.close` when its socket is open, and otherwise every process on this run's own profile folder, because its launcher can hand over to a relaunched browser
// that is no child of ours; then each child's whole tree by its PID while its parent still runs.
// `node src/Daoris.Page/capture.ts [--to <name>] [id...]` writes `_fixtures/gallery/<name>/<id>/<frame>.png` (`captures` unless named, so a slice can keep `before` beside
// `after`), every fixture unless ids are named; a name that is not one folder, or an id the gallery does not hold, is refused.
import { spawn, type ChildProcess } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, watch, writeFileSync } from "node:fs";
import { rm } from "node:fs/promises";
import { createServer, type AddressInfo } from "node:net";
import { join, relative } from "node:path";
import { parseArgs } from "node:util";
import { killHolding, killTree } from "../../tools/timed.mjs";
import { frameAddress, frames, height, states as known, type Frame } from "./src/gallery/frames.ts";

const page = import.meta.dirname;
const scratch = join(page, "..", "..", "_fixtures", "gallery");
const startMs = 60_000;   // the dev server's and Edge's deadline to say they are listening
const shotMs = 60_000;    // one picture's deadline, from opening the frame to the picture written
const together = 4;       // frames drawn at once, each in its own window of the one Edge

const { values, positionals } = parseArgs({ allowPositionals: true, options: { to: { type: "string", default: "captures" } } });
const unknown = positionals.filter((id) => !known.includes(id));
if (!/^[\w-]+$/.test(values.to) || unknown.length > 0) {
  console.log(unknown.length > 0 ? `no fixture is called ${unknown.join(", ")}; the gallery holds ${known.join(", ")}` : `--to names one folder under _fixtures/gallery (letters, digits, - and _)`);
  process.exit(2);
}
const out = join(scratch, values.to);
const ids = positionals.length > 0 ? positionals : known;

const started = new Set<ChildProcess>();
/// A child whose output nothing reads gets none, so it cannot block on a full pipe.
function start(cmd: string, args: string[], env = process.env, output: "pipe" | "ignore" = "pipe"): ChildProcess {
  const child = spawn(cmd, args, { cwd: page, env, stdio: ["ignore", output, output], windowsHide: true });
  started.add(child);
  return child;
}
function stop(child: ChildProcess): void {
  if (started.delete(child) && child.pid && child.exitCode === null && child.signalCode === null) killTree(child.pid);
}

/// What the child prints that matches, or nothing by the deadline or its end.
const heard = (child: ChildProcess, pattern: RegExp, ms: number) => new Promise<RegExpMatchArray | undefined>((done) => {
  let said = "";
  const timer = setTimeout(() => done(undefined), ms);
  const hear = (chunk: Buffer) => { said += chunk.toString(); const m = said.match(pattern); if (m) { clearTimeout(timer); done(m); } };
  child.stdout?.on("data", hear);
  child.stderr?.on("data", hear);
  child.on("exit", () => { clearTimeout(timer); done(undefined); });
});

const within = <T>(ms: number, work: Promise<T>) => new Promise<T>((done, fail) => {
  const timer = setTimeout(() => fail(new Error(`no picture within ${ms / 1000} s`)), ms);
  work.then((value) => { clearTimeout(timer); done(value); }, (fault) => { clearTimeout(timer); fail(fault); });
});

function edge(): string {
  const places = [process.env["ProgramFiles(x86)"], process.env.ProgramFiles, process.env.LOCALAPPDATA].flatMap((root) => (root ? [join(root, "Microsoft", "Edge", "Application", "msedge.exe")] : []));
  const found = places.find((place) => existsSync(place));
  if (!found) throw new Error(`Microsoft Edge is at none of its standard places: ${places.join(", ")}`);
  return found;
}

/// Where Edge's DevTools listen. Chromium writes the port and the browser target's path to `DevToolsActivePort` in its profile once it listens; the launcher's own
/// output can end before that, when it exits to hand over to a relaunched browser.
const listening = (profile: string, launcher: ChildProcess, ms: number) => new Promise<string>((done, fail) => {
  const file = join(profile, "DevToolsActivePort");
  let launcherEnd = "while its launcher still ran";
  const read = () => {
    try {
      const [port, path] = readFileSync(file, "utf8").split(/\r?\n/);
      if (port && path) { finish(); done(`ws://127.0.0.1:${port}${path}`); }
    } catch { }   // not written yet
  };
  const watcher = watch(join(profile, ".."), { recursive: true }, (_, name) => { if (!name || name.endsWith("DevToolsActivePort")) read(); });
  const timer = setTimeout(() => { finish(); fail(new Error(`Edge wrote no ${file} within ${ms / 1000} s, ${launcherEnd}`)); }, ms);
  launcher.on("exit", (code) => { launcherEnd = `after its launcher exited with code ${code}`; });
  function finish() { clearTimeout(timer); watcher.close(); }
  read();
});

const freePort = () => new Promise<number>((done, fail) => {
  const probe = createServer().on("error", fail).listen(0, "127.0.0.1", () => { const { port } = probe.address() as AddressInfo; probe.close(() => done(port)); });
});

type Message = { id?: number; result?: Record<string, any>; error?: { message: string }; method?: string; sessionId?: string };

/// The DevTools protocol over the browser's socket: a command answered by its id, and the next event of a name in a window.
function devtools(url: string) {
  const socket = new WebSocket(url);
  const waiting = new Map<number, (message: Message) => void>();
  const listening = new Set<(message: Message) => void>();
  let next = 0;
  socket.addEventListener("message", (event) => {
    const message: Message = JSON.parse(String(event.data));
    if (message.id !== undefined) waiting.get(message.id)?.(message);
    else for (const hear of [...listening]) hear(message);
  });
  const open = new Promise<void>((done, fail) => { socket.addEventListener("open", () => done()); socket.addEventListener("error", () => fail(new Error("the DevTools socket did not open"))); });
  const closed = new Promise<void>((done) => socket.addEventListener("close", () => done()));
  const send = (method: string, params: object = {}, sessionId?: string) => new Promise<Record<string, any>>((done, fail) => {
    const id = ++next;
    waiting.set(id, (reply) => { waiting.delete(id); if (reply.error) fail(new Error(`${method}: ${reply.error.message}`)); else done(reply.result ?? {}); });
    socket.send(JSON.stringify({ id, method, params, sessionId }));
  });
  const once = (method: string, sessionId: string) => new Promise<void>((done) => {
    const hear = (message: Message) => { if (message.method === method && message.sessionId === sessionId) { listening.delete(hear); done(); } };
    listening.add(hear);
  });
  /// Ends the browser itself; the socket closing as it goes is the proof, since it can go before it answers.
  const quit = async (ms: number) => {
    send("Browser.close").catch(() => {});
    let timer: NodeJS.Timeout | undefined;
    const ended = await Promise.race([closed.then(() => true), new Promise<boolean>((done) => { timer = setTimeout(() => done(false), ms); })]);
    clearTimeout(timer);
    socket.close();
    if (!ended) throw new Error(`Edge did not close within ${ms / 1000} s`);
  };
  return { open, send, once, quit };
}
type Devtools = ReturnType<typeof devtools>;

// Resolves with what the page says of its fixture, `ready` or `error`, as soon as it says it.
const drawn = `new Promise((done) => {
  const root = document.documentElement, said = () => root.dataset.fixtureState;
  if (said()) return done(said());
  new MutationObserver((_, watch) => { if (said()) { watch.disconnect(); done(said()); } }).observe(root, { attributes: true });
})`;

async function openWindow(browser: Devtools): Promise<string> {
  const { targetId } = await browser.send("Target.createTarget", { url: "about:blank", newWindow: true });
  const { sessionId } = await browser.send("Target.attachToTarget", { targetId, flatten: true });
  await browser.send("Page.enable", {}, sessionId);
  await browser.send("Emulation.setEmulatedMedia", { features: [{ name: "prefers-reduced-motion", value: "reduce" }] }, sessionId);
  return sessionId;
}

async function shoot(browser: Devtools, sessionId: string, url: string, frame: Frame, file: string): Promise<void> {
  await browser.send("Emulation.setDeviceMetricsOverride", { width: frame.width, height, deviceScaleFactor: 1, mobile: false }, sessionId);
  const loaded = browser.once("Page.loadEventFired", sessionId);
  await browser.send("Page.navigate", { url }, sessionId);
  await loaded;
  const { result } = await browser.send("Runtime.evaluate", { expression: drawn, awaitPromise: true, returnByValue: true }, sessionId);
  if (result.value !== "ready") throw new Error(`the page said ${result.value}`);
  const { data } = await browser.send("Page.captureScreenshot", { format: "png" }, sessionId);
  writeFileSync(file, Buffer.from(data, "base64"));
  const id = new URL(url).searchParams.get("id");
  const expression = `import("/gallery/interactions.ts").then(m => m.checks[${JSON.stringify(id)}]?.())`;
  const proof = await browser.send("Runtime.evaluate", { expression, awaitPromise: true }, sessionId);
  if (proof.exceptionDetails) throw Error(proof.exceptionDetails.exception?.description ?? id + " check failed.");
}

const shots = ids.flatMap((id) => frames.map((frame) => ({ id, frame, file: join(out, id, `${frame.name}.png`) })));
const taken: string[] = [];
const missed: string[] = [];
mkdirSync(scratch, { recursive: true });
const run = mkdtempSync(join(scratch, ".run-"));
const profile = join(run, "edge");
let browserTools: Devtools | undefined;
let ending: Promise<void> | undefined;
/// Ends what the run started, once, on whichever path gets here first.
const end = () => ending ??= (async () => {
  let closed = false;
  try { if (browserTools) { await browserTools.quit(startMs); closed = true; } } catch (fault) { missed.push(`the run: ${(fault as Error).message}`); }
  if (!closed) killHolding(`--user-data-dir=${profile}`);   // the folder is this run's own, so whatever holds it is ours
  for (const child of [...started].reverse()) stop(child);   // Edge's launcher if it is still the browser, then the dev server
})();
// The DevTools socket can close before Edge releases the profile files on Windows.
const tidy = async () => {
  try { await rm(run, { recursive: true, force: true, maxRetries: 5 }); }
  catch (fault) { console.log(`left the run folder ${relative(process.cwd(), run)}: ${(fault as Error).message}`); }
};
process.on("SIGINT", () => { void end().finally(tidy).finally(() => process.exit(130)); });
try {
  const port = await within(startMs, freePort());
  const server = start(process.execPath, [join(page, "node_modules", "vite", "bin", "vite.js"), "--host", "127.0.0.1", "--port", String(port), "--strictPort", "--clearScreen", "false"],
    { ...process.env, DAORIS_VITE_CACHE: join(run, "vite") });
  if (!(await heard(server, /ready in/i, startMs))) throw new Error(`the dev server did not say it was ready within ${startMs / 1000} s`);
  const browser = start(edge(), ["--headless", "--disable-gpu", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync",
    "--force-device-scale-factor=1", "--remote-debugging-port=0", `--user-data-dir=${profile}`, "about:blank"], process.env, "ignore");
  const tools = devtools(await listening(profile, browser, startMs));
  await within(startMs, tools.open);
  browserTools = tools;
  const queue = [...shots];
  await Promise.all(Array.from({ length: together }, async () => {
    const sessionId = await within(startMs, openWindow(tools));
    for (let shot = queue.shift(); shot; shot = queue.shift()) {
      const name = `${shot.id} ${shot.frame.name}`;
      try {
        mkdirSync(join(shot.file, ".."), { recursive: true });
        rmSync(shot.file, { force: true });
        await within(shotMs, shoot(tools, sessionId, `http://127.0.0.1:${port}/${frameAddress(shot.id, shot.frame)}`, shot.frame, shot.file));
        taken.push(name);
      } catch (fault) {
        missed.push(`${name}: ${(fault as Error).message}`);
      }
    }
  }));
} catch (fault) {
  missed.push(`the run: ${(fault as Error).message}`);
} finally {
  await end();
}
await tidy();
for (const line of missed) console.log(`not captured: ${line}`);
console.log(`gallery: ${taken.length} of ${shots.length} pictures in ${relative(process.cwd(), out) || "."}`);
process.exit(taken.length === shots.length && missed.length === 0 ? 0 : 1);
