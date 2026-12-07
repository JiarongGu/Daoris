// The gallery's captures: starts the page's dev server on a free port, has Microsoft Edge (headless, from its standard install places) take one picture of each fixture in
// each frame, and stops every process it started, by its PID, at the latest by its deadline. `node src/Daoris.Page/capture.ts [--to <name>] [id...]` writes
// `_fixtures/gallery/<name>/<id>/<frame>.png` (`captures` unless named, so a slice can keep `before` beside `after`), every fixture unless ids are named.
import { spawn, type ChildProcess } from "node:child_process";
import { existsSync, mkdirSync, readdirSync, rmSync } from "node:fs";
import { createServer, type AddressInfo } from "node:net";
import { join, relative } from "node:path";
import { parseArgs } from "node:util";
import { killTree } from "../../tools/timed.mjs";
import { fixtureId, frameAddress, frames, height } from "./src/gallery/frames.ts";

const page = import.meta.dirname;
const serverMs = 60_000;   // the dev server's deadline to say it is ready
const shotMs = 60_000;     // one picture's deadline
const together = 4;        // pictures taken at once, each by its own Edge with its own profile

const { values, positionals } = parseArgs({ allowPositionals: true, options: { to: { type: "string", default: "captures" } } });
const out = join(page, "..", "..", "_fixtures", "gallery", values.to);
const profiles = join(page, "..", "..", "_fixtures", "gallery", ".edge");

const started = new Set<number>();
function start(cmd: string, args: string[], piped = false): ChildProcess {
  const child = spawn(cmd, args, { cwd: page, stdio: ["ignore", piped ? "pipe" : "ignore", "ignore"], windowsHide: true });
  if (child.pid) started.add(child.pid);
  return child;
}
function stop(child: ChildProcess): void {
  if (child.pid && started.delete(child.pid)) killTree(child.pid);
}
process.on("SIGINT", () => { for (const pid of started) killTree(pid); process.exit(130); });

function edge(): string {
  const places = [process.env["ProgramFiles(x86)"], process.env.ProgramFiles, process.env.LOCALAPPDATA].flatMap((root) => (root ? [join(root, "Microsoft", "Edge", "Application", "msedge.exe")] : []));
  const found = places.find((place) => existsSync(place));
  if (!found) throw new Error(`Microsoft Edge is at none of its standard places: ${places.join(", ")}`);
  return found;
}

const freePort = () => new Promise<number>((done, fail) => {
  const probe = createServer().on("error", fail).listen(0, "127.0.0.1", () => { const { port } = probe.address() as AddressInfo; probe.close(() => done(port)); });
});

/// Resolves when the child prints `ready`, or false at the deadline or its end.
const ready = (child: ChildProcess, ms: number) => new Promise<boolean>((done) => {
  const timer = setTimeout(() => done(false), ms);
  child.stdout?.on("data", (chunk: Buffer) => { if (/ready in/i.test(chunk.toString())) { clearTimeout(timer); done(true); } });
  child.on("exit", () => { clearTimeout(timer); done(false); });
});

/// Runs a command to its end, or ends its tree at the deadline: whether it ended by itself with 0.
const run = (cmd: string, args: string[], ms: number) => new Promise<boolean>((done) => {
  const child = start(cmd, args);
  const timer = setTimeout(() => { stop(child); done(false); }, ms);
  child.on("exit", (code) => { clearTimeout(timer); stop(child); done(code === 0); });
  child.on("error", () => { clearTimeout(timer); stop(child); done(false); });
});

const ids = positionals.length > 0 ? positionals
  : readdirSync(join(page, "src"), { recursive: true, encoding: "utf8" }).filter((file) => file.endsWith(".fixture.tsx")).map(fixtureId).sort();
const browser = edge();
const port = await freePort();
const server = start(process.execPath, [join(page, "node_modules", "vite", "bin", "vite.js"), "--host", "127.0.0.1", "--port", String(port), "--strictPort", "--clearScreen", "false"], true);
const failed: string[] = [];
try {
  if (!(await ready(server, serverMs))) throw new Error(`the dev server did not say it was ready within ${serverMs / 1000} s`);
  const shots = ids.flatMap((id) => frames.map((frame) => ({ id, frame, file: join(out, id, `${frame.name}.png`) })));
  const take = async (slot: number) => {
    for (let shot = shots.shift(); shot; shot = shots.shift()) {
      mkdirSync(join(shot.file, ".."), { recursive: true });
      rmSync(shot.file, { force: true });
      const ok = await run(browser, ["--headless", "--disable-gpu", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
        "--force-device-scale-factor=1", `--user-data-dir=${join(profiles, String(slot))}`, `--window-size=${shot.frame.width},${height}`, "--virtual-time-budget=5000",
        `--screenshot=${shot.file}`, `http://127.0.0.1:${port}/${frameAddress(shot.id, shot.frame)}`], shotMs);
      if (!ok || !existsSync(shot.file)) failed.push(`${shot.id} ${shot.frame.name}`);
    }
  };
  await Promise.all(Array.from({ length: together }, (_, slot) => take(slot)));
} finally {
  stop(server);
  for (const pid of started) killTree(pid);
  rmSync(profiles, { recursive: true, force: true, maxRetries: 5 });
}
for (const shot of failed) console.log(`not captured: ${shot}`);
console.log(`gallery: ${ids.length * frames.length - failed.length} of ${ids.length * frames.length} pictures in ${relative(process.cwd(), out) || "."}`);
process.exit(failed.length === 0 ? 0 : 1);
