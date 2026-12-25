// A run of the gallery always comes back, says which frames it is about, and leaves nothing behind. Shown on a page of a few lines, so it is about the run alone.
import { after, test } from "node:test";
import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { once } from "node:events";
import { mkdirSync, mkdtempSync, readdirSync, rmSync } from "node:fs";
import { join } from "node:path";
import { pathToFileURL } from "node:url";
import { scratch, together, visit, type Shot } from "./headless.ts";
import { frames } from "./src/gallery/frames.ts";

const page = `<!doctype html><script>
  const id = new URLSearchParams(location.search).get("id"), said = document.documentElement.dataset;
  globalThis.galleryChecks = { wrong() { throw Error("the words of the check"); }, loops() { for (;;); }, waits: () => new Promise(() => {}) };
  if (id === "broken") { said.fault = "a part is missing"; said.fixtureState = "error"; }
  else if (id !== "silent") said.fixtureState = "ready";
</script>`;
const site = { get: (path: string) => (path === "gallery.html" ? page : undefined) };
const shots = (...ids: string[]): Shot[] => ids.map(id => ({ id, frame: frames[0]! }));

mkdirSync(scratch, { recursive: true });
const folder = mkdtempSync(join(scratch, "test-"));
after(() => rmSync(folder, { recursive: true, force: true, maxRetries: 8 }));
const nothingLeft = () => assert.deepEqual(readdirSync(folder), []);

test("each frame answers for itself, and one that holds its window does not hold the next frame", async () => {
  // Every window is held once before the last frames are reached.
  const waiting = together - 2, { missed, ...rest } = await visit(site, shots("loops", "loops", ...Array(waiting).fill("waits"), "wrong", "broken", "fine", "fine", "fine", "fine"), { folder, shotMs: 4_000 });
  const why = (id: string) => missed.filter(({ shot }) => shot.id === id).map(each => each.why.split("\n")[0]);
  assert.deepEqual(["loops", "waits", "wrong", "broken", "fine"].map(why), [
    Array(2).fill("no answer within 4 s"), Array(waiting).fill("no answer within 4 s"), ["Error: the words of the check"], ["the page said error: a part is missing"], []]);
  assert.deepEqual(rest, { unfinished: [], ended: undefined, left: undefined });
  nothingLeft();
});

test("a run whose states stop answering ends early and says what it left", async () => {
  const { ended, missed, unfinished, left } = await visit(site, shots("loops", "waits", "silent", "silent", ...Array(40).fill("waits")), { folder, shotMs: 1_000 });
  assert.match(ended!, /gave no answer within 1 s each/);
  assert.ok(unfinished.length > 30, `${unfinished.length} left`);
  assert.equal(missed.length + unfinished.length, 44, "a frame was counted twice or lost");
  assert.equal(left, undefined);
  nothingLeft();
});

/// Ends a run's browser with its own helpers first, as happens to one that is brought down: it still answers for its frames as it goes, and what it says is that
/// their pages did not open. This process is held meanwhile.
const bringDown = (profiles: string) => spawnSync("powershell", ["-NoProfile", "-NonInteractive", "-Command", `
  $all = Get-CimInstance Win32_Process -Filter "Name='msedge.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine.Contains($env:PROFILES) }
  $helpers, $browser = $all.Where({ $_.CommandLine -match '--type=' }, 'Split')
  Stop-Process -Force -ErrorAction SilentlyContinue -Id $helpers.ProcessId
  Start-Sleep -Milliseconds 500
  Stop-Process -Force -ErrorAction SilentlyContinue -Id $browser.ProcessId`], { env: { ...process.env, PROFILES: profiles }, windowsHide: true });

test("a run ends at once when it is told to or its browser is gone", async () => {
  const halt = new AbortController();
  const told = await visit({ get: () => { halt.abort(new Error("told to")); return page; } }, shots("waits", "fine"), { folder, halt });
  assert.deepEqual([told.ended, told.unfinished.length, told.left], ["told to", 2, undefined]);
  let killed = false;
  const died = await visit({ get: () => { if (!killed) { killed = true; bringDown(folder); } return page; } }, shots("waits", "waits"), { folder });
  assert.match(died.ended!, /Edge ended by itself/);
  assert.deepEqual([died.missed, died.unfinished.length, died.left], [[], 2, undefined]);
  nothingLeft();
});

test("a run that is killed outright takes its browser along, and the next one clears its folder", { timeout: 60_000 }, async () => {
  const script = `import { visit } from ${JSON.stringify(pathToFileURL(join(import.meta.dirname, "headless.ts")).href)};
    await visit({ get: () => { console.log("open"); return ${JSON.stringify(page)}; } }, [{ id: "waits", frame: ${JSON.stringify(frames[0])} }], { folder: process.argv[1] });`;
  // Under a compatibility layer Edge's launcher starts another browser and leaves, unless it is told not to.
  const holder = spawn(process.execPath, ["--input-type=module", "-e", script, folder], { stdio: ["ignore", "pipe", "inherit"], windowsHide: true, env: { ...process.env, __COMPAT_LAYER: "RunAsInvoker" } });
  await once(holder.stdout, "data");
  holder.kill("SIGKILL");
  await once(holder, "exit");
  assert.equal(readdirSync(folder).length, 1);
  assert.deepEqual(await visit(site, shots("fine"), { folder }), { missed: [], unfinished: [], ended: undefined, left: undefined });
  nothingLeft();   // Windows keeps the files of a browser that still runs
});
