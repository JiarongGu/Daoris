// The gallery's captures: starts the page's dev server on a free port and one Microsoft Edge (headless, from its standard install places, on a profile folder of this run's
// own), opens each fixture in each frame at the frame's size, waits until the page says the fixture is drawn (`data-fixture-state`), and takes its picture over the DevTools
// protocol, under reduced motion so a picture is the still end of every motion. Every process it started ends, each whole tree by its PID while its parent still runs.
// `node src/Daoris.Page/capture.ts [--to <name>] [id...]` writes `_fixtures/gallery/<name>/<id>/<frame>.png` (`captures` unless named, so a slice can keep `before` beside
// `after`), every fixture unless ids are named; a name that is not one folder, or an id the gallery does not hold, is refused.
import { spawn, type ChildProcess } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { createServer, type AddressInfo } from "node:net";
import { join, relative } from "node:path";
import { parseArgs } from "node:util";
import { killTree } from "../../tools/timed.mjs";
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
function start(cmd: string, args: string[], env = process.env): ChildProcess {
  const child = spawn(cmd, args, { cwd: page, env, stdio: ["ignore", "pipe", "pipe"], windowsHide: true });
  started.add(child);
  return child;
}
function stop(child: ChildProcess): void {
  if (started.delete(child) && child.pid && child.exitCode === null && child.signalCode === null) killTree(child.pid);
}
process.on("SIGINT", () => { for (const child of [...started].reverse()) stop(child); process.exit(130); });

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
  const send = (method: string, params: object = {}, sessionId?: string) => new Promise<Record<string, any>>((done, fail) => {
    const id = ++next;
    waiting.set(id, (reply) => { waiting.delete(id); if (reply.error) fail(new Error(`${method}: ${reply.error.message}`)); else done(reply.result ?? {}); });
    socket.send(JSON.stringify({ id, method, params, sessionId }));
  });
  const once = (method: string, sessionId: string) => new Promise<void>((done) => {
    const hear = (message: Message) => { if (message.method === method && message.sessionId === sessionId) { listening.delete(hear); done(); } };
    listening.add(hear);
  });
  return { open, send, once, close: () => socket.close() };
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

// Run in the page after saving the still. Only a laid-out transcript can
// tell us whether Earlier and a growing last entry moved the reader.
async function checkDraft(ask: boolean) {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const toggle = document.querySelector<HTMLButtonElement>("[data-region=title-strip] button")!;
  if (toggle.getAttribute("aria-expanded") === "false") {
    toggle.click();
    await frame();
    const side = document.querySelector<HTMLElement>("[data-region=sessions]")!;
    if (getComputedStyle(side).position !== "absolute") throw Error("The narrow list displaced the draft");
    side.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
    await frame();
    if (side.isConnected) throw Error("Escape left the narrow list open");
  }
  if (ask) {
    if (document.querySelector("textarea")) throw Error("The live ask did not replace the composer");
    document.querySelector<HTMLButtonElement>("[data-tone=prompt] button.primary")!.click();
    await frame();
    if (document.querySelector("[data-tone=prompt]") || !document.querySelector("[data-region=dock] [data-disclosure]")) throw Error("Missing receipt");
  }
  const draft = document.querySelector("textarea")!;
  if (!draft?.value) throw Error("Missing refused draft");
  const enter = (isComposing: boolean, repeat = false) => draft.dispatchEvent(new KeyboardEvent("keydown", {
    key: "Enter", bubbles: true, cancelable: true, isComposing, repeat,
  }));
  const original = draft.value;
  if (!enter(true)) throw Error("The IME lost Enter");
  await frame();
  if (draft.value !== original) throw Error("Composition submitted the draft");
  enter(false, true);
  await frame();
  if (draft.value !== original) throw Error("Key repeat submitted the draft");
  const entry = document.querySelector<HTMLDetailsElement>('[data-row="attempt"] details')!;
  entry.open = true;
  const { setLanguage, lang, ui } = await import("/core/translate.ts");
  setLanguage(lang === "en" ? "zh-Hans" : "en");
  if (enter(false)) throw Error("Enter did not submit");
  await frame();
  if (draft.value || !document.querySelector('[role="status"]')) throw Error("A successful Send did not clear the draft");
  if (!entry.isConnected || !entry.open || !entry.querySelector("summary")!.textContent!.includes(ui("views.attempt", { number: "1" }))
    || entry.querySelector("dt")!.textContent !== ui("record")) throw Error("The open transcript kept the previous language");
  return true;
}

async function checkNavigation() {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const toggle = document.querySelector<HTMLButtonElement>("[data-region=title-strip] button")!;
  const narrow = toggle.getAttribute("aria-expanded") === "false";
  const side = () => document.querySelector("nav");
  const key = (name: string, composing = false, repeat = false) => document.activeElement!.dispatchEvent(
    new KeyboardEvent("keydown", { key: name, ctrlKey: name === "k", bubbles: true, cancelable: true, isComposing: composing, repeat }));
  async function search(text: string) {
    key("k");
    await frame();
    const input = side()?.querySelector("input");
    if (!input || document.activeElement !== input) throw Error("Search did not take focus");
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, text);
    input.dispatchEvent(new Event("input", { bubbles: true }));
    await frame();
    return input;
  }
  toggle.focus();
  key("k", true);
  await frame();
  if (document.activeElement !== toggle) throw Error("IME opened search");
  for (const name of ["stop", "send"]) {
    const button = document.querySelector<HTMLButtonElement>(`[data-command="${name}"]`)!;
    await search(button.textContent!);
    key("Enter");
    await frame();
    if (document.activeElement !== button) throw Error("Search missed " + name);
    if (key("Enter", false, true)) throw Error("Held Enter could activate " + name);
    if (!key("Enter")) throw Error("A fresh Enter could not activate " + name);
  }
  const input = await search("greenhouse");
  if (side()!.querySelectorAll("[data-region=session-item]").length !== 1) throw Error("Last words did not filter sessions");
  key("Enter", true);
  await frame();
  if (!input.isConnected || document.activeElement !== input) throw Error("IME selected a result");
  key("Enter");
  await frame();
  if (!document.querySelector("main h1")?.textContent?.includes("整理花园笔记")) throw Error("Wrong session opened");
  if (narrow && side()) throw Error("The drawer covered the selected session");
  if (document.activeElement !== document.querySelector("main")) throw Error("Lost focus after selection");
  key("k");
  await frame();
  side()!.querySelector<HTMLButtonElement>("button.primary")!.click();
  await frame();
  if (!document.activeElement?.matches("main textarea")) throw Error("New session missed the brief");
  return true;
}

async function checkSettings() {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const tab = () => document.querySelector<HTMLButtonElement>('main [role=tab][aria-selected=true]')!;
  const next = (composing: boolean) => tab().dispatchEvent(
    new KeyboardEvent("keydown", { key: "ArrowRight", bubbles: true, cancelable: true, isComposing: composing }));
  const edit = document.querySelector<HTMLButtonElement>('[data-command="setting/general.theme"] button:last-child')!;
  edit.click();
  await frame();
  if (!document.activeElement?.matches("[data-row=draft] select")) throw Error("Theme missed its choices");
  document.querySelector<HTMLButtonElement>("[data-row=draft] button")!.click();
  await frame();
  if (document.activeElement !== edit.closest("article")) throw Error("Discard lost the setting");
  const person = tab();
  person.focus();
  next(true);
  await frame();
  if (person !== tab()) throw Error("Composition switched scopes");
  next(false);
  await frame();
  if (document.activeElement !== tab() || tab() === person) throw Error("Lost the workspace tab");
  const input = document.querySelector<HTMLInputElement>('main input[type=search]')!;
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, "@modified autumn");
  input.dispatchEvent(new Event("input", { bubbles: true }));
  await frame();
  const found = document.querySelectorAll("main article");
  if (found.length !== 1 || !found[0]!.textContent?.includes("春天")) throw Error("Search missed the overridden value");
  return true;
}

async function checkPermissions() {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const button = (selector: string) => document.querySelector<HTMLButtonElement>(selector)!;
  const outside = document.querySelector("[data-row=constraint]")!;
  if (outside.querySelector("button, select") || !outside.textContent?.includes("/work/limits.json"))
    throw Error("Outside constraint lost its source or offered edits");
  const edit = button("[data-row=rule] article button:last-child");
  edit.click();
  await frame();
  const cell = document.querySelector<HTMLSelectElement>("[data-row=draft] select")!;
  if (cell !== document.activeElement || cell.value !== "ask" || cell.options.length !== 3)
    throw Error("The gate verdict displaced the local door setting");
  button("[data-row=draft] button").click();
  await frame();
  if (document.activeElement !== edit.closest("article")) throw Error("Lost the permission row");
  button("[data-command=companion]").click();
  await frame();
  button("[data-row=rule] article button").click();
  await frame();
  if (!document.querySelector("[data-row=draft]")?.textContent?.includes("act.*"))
    throw Error("Revocation did not show the original declaration");
  return true;
}

async function checkAccounts() {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const button = (selector: string) => document.querySelector<HTMLButtonElement>(selector)!;
  const command = (name: string) => button('[data-command="' + name + '"]');
  if (!document.querySelector("main meter") || !document.querySelector("main [data-row=account] [role=status]"))
    throw Error("Account usage or sign-in prompt missing");
  const menu = command("accountMenu");
  menu.click();
  await frame();
  if (!document.activeElement?.matches("[role=menuitem]")) throw Error("Menu missed focus");
  document.activeElement.dispatchEvent(new KeyboardEvent("keydown", { key: "Escape", bubbles: true }));
  await frame();
  if (document.activeElement !== menu || document.querySelector("[role=menu]")) throw Error("Menu did not return focus");
  command("roles").click();
  await frame();
  const edits = document.querySelectorAll<HTMLButtonElement>('main [data-layout=panel] button');
  edits[edits.length - 1]!.click();
  await frame();
  const select = () => document.querySelectorAll<HTMLSelectElement>("[data-row=draft] select");
  const model = select()[2]!;
  if (model.value !== "Summer" || !model.selectedOptions[0]?.disabled) throw Error("Missing model silently changed");
  const fallback = () => Array.from(select()).at(-1)!;
  if (fallback().value !== "Summer" || !fallback().selectedOptions[0]?.disabled) throw Error("Fallback lost the primary pin");
  select()[1]!.value = "night";
  select()[1]!.dispatchEvent(new Event("change", { bubbles: true }));
  await frame();
  if (select()[2]!.value !== "Summer" || select()[2]!.selectedOptions[0]?.disabled) throw Error("Wrong account catalogue");
  if (fallback().selectedOptions[0]?.disabled) throw Error("Fallback kept the old pin");
  return true;
}

async function checkHistory(restarting: boolean) {
  const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));
  const area = document.querySelector<HTMLElement>("[data-region=transcript] [data-scroll=true]")!;
  const foot = () => Math.abs(area.scrollTop + area.clientHeight - area.scrollHeight) <= 2;
  if (restarting) {
    const issues = [];
    const summaries = ["attempt", "run", "turn"].map(kind => area.querySelector<HTMLElement>(`[data-kind="${kind}"] summary`)!);
    const head = document.querySelector<HTMLElement>("[data-region=session-head] summary")!;
    const style = (el: HTMLElement) => {
      const s = getComputedStyle(el);
      return [s.color, s.fontSize, s.gap, s.padding, s.borderRadius].join();
    };
    if (style(head) !== style(summaries[0]!)) issues.push("Header and transcript use different disclosures.");
    if (innerWidth >= 1024 && new Set(summaries.map(el => el.getBoundingClientRect().top)).size !== 1)
      issues.push("Short attempt, run and turn should fit together.");
    head.click();
    const context = document.querySelector<HTMLElement>("[data-region=session-head] details details summary");
    if (!context || style(context) !== style(head)) issues.push("Context needs the same disclosure.");
    if (issues.length) throw Error(issues.join(" "));
    context!.click();
    await frame();
    const brief = area.querySelector('[data-kind="brief"] p')!.textContent!;
    if (!document.querySelector("[data-region=context]")?.textContent?.includes(brief)) throw Error("Context did not load on disclosure.");
    head.click();
    await frame();
    document.querySelector<HTMLButtonElement>('[role="alert"] button')!.click();
    const last = area.querySelector<HTMLElement>("article:last-child")!;
    last.style.paddingBottom = area.clientHeight + "px";
    await frame();
    if (!foot()) throw Error("The reader did not follow the growing entry.");
    area.querySelector("button")!.click();
    for (const failure of ["refusal", "timeout"]) {
      await frame();
      const retry = document.querySelector<HTMLButtonElement>('[role="status"] button');
      if (!retry) throw Error("Missing retry after " + failure);
      last.style.paddingBottom = last.offsetHeight + "px";
      await frame();
      if (!foot()) {
        const jump = document.querySelector<HTMLButtonElement>("[data-region=jump] button");
        if (!jump) throw Error("Earlier stranded the reader after " + failure);
        jump.click();
        await frame();
      }
      if (failure === "timeout") {
        area.style.overflowAnchor = "none";
        area.scrollTop = 0;
        await frame();
        const first = area.querySelector<HTMLElement>("[data-row]")!;
        const offset = () => first.getBoundingClientRect().top - area.getBoundingClientRect().top;
        const before = offset();
        retry.click();
        await frame();
        if (Math.abs(offset() - before) > 4) throw Error("Retry lost the Earlier anchor.");
      } else retry.click();
    }
    await frame();
    if (!area.querySelector('[data-row="entry/1"]')) throw Error("Retry lost the longer tail.");
    if (document.querySelector('[role="alert"]')) throw Error("The new stream repeated the dismissed loss.");
    return true;
  }
  if (area.scrollHeight <= area.clientHeight || !foot()) throw Error("History did not open at the foot.");
  area.scrollTop = 0;
  await frame();
  const first = area.querySelector<HTMLElement>("[data-row]")!;
  const radius = (selector: string) => getComputedStyle(document.querySelector(selector)!).borderRadius;
  if (radius("[data-region=jump] button") !== radius("[data-region=earlier] button")) throw Error("Transcript buttons have different radii.");
  const top = first.getBoundingClientRect().top;
  area.querySelector("button")!.click();
  await frame();
  if (area.querySelector("[data-row]") === first || Math.abs(first.getBoundingClientRect().top - top) > 4)
    throw Error("Earlier lost the reading position.");
  const old = area.scrollTop;
  const last = area.querySelector<HTMLElement>("article:last-child")!;
  last.style.paddingBottom = "220px";
  await frame();
  if (Math.abs(area.scrollTop - old) > 1) throw Error("Pulled to the foot after scrolling away.");
  document.querySelector<HTMLButtonElement>("[data-region=jump] button")!.click();
  await frame();
  last.style.paddingBottom = "440px";
  await frame();
  if (!foot()) throw Error("The reader did not resume following the foot.");
  area.scrollTop = old;
  await frame();
  const offset = first.getBoundingClientRect().top;
  const toggle = document.querySelector<HTMLButtonElement>("[data-region=title-strip] button")!;
  async function visit(selector: string) {
    if (!document.querySelector("nav")) { toggle.click(); await frame(); }
    document.querySelector<HTMLButtonElement>("nav " + selector)!.click();
    await frame();
  }
  await visit("button.primary");
  await visit("[data-section=active] [data-result] button");
  const back = document.querySelector<HTMLElement>(`[data-row="${first.dataset.row}"]`);
  if (!back || Math.abs(back.getBoundingClientRect().top - offset) > 4) throw Error("Reopening lost the saved reading position");
  return true;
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
  if (id === "navigation" || id === "settings" || id === "settings-accounts" || id === "settings-permissions") {
    const check = id === "navigation" ? checkNavigation : id === "settings" ? checkSettings :
      id === "settings-permissions" ? checkPermissions : checkAccounts;
    const proof = await browser.send("Runtime.evaluate", { expression: "(" + check.toString() + ")()", awaitPromise: true }, sessionId);
    if (!proof.result.value) throw Error(proof.exceptionDetails?.exception?.description ?? id + " check failed.");
  }
  if (id === "refused" || id === "ask") {
    const proof = await browser.send("Runtime.evaluate", { expression: "(" + checkDraft.toString() + ")(" + (id === "ask") + ")", awaitPromise: true }, sessionId);
    if (!proof.result.value) throw Error(proof.exceptionDetails?.exception?.description ?? "Draft check failed.");
  }
  if (id === "history" || id === "restart") {
    const proof = await browser.send("Runtime.evaluate", { expression: "(" + checkHistory.toString() + ")(" + (id === "restart") + ")", awaitPromise: true }, sessionId);
    if (!proof.result.value) throw Error(proof.exceptionDetails?.exception?.description ?? "History check failed.");
  }
}

const shots = ids.flatMap((id) => frames.map((frame) => ({ id, frame, file: join(out, id, `${frame.name}.png`) })));
const taken: string[] = [];
const missed: string[] = [];
mkdirSync(scratch, { recursive: true });
const run = mkdtempSync(join(scratch, ".run-"));
try {
  const port = await within(startMs, freePort());
  const server = start(process.execPath, [join(page, "node_modules", "vite", "bin", "vite.js"), "--host", "127.0.0.1", "--port", String(port), "--strictPort", "--clearScreen", "false"],
    { ...process.env, DAORIS_VITE_CACHE: join(run, "vite") });
  if (!(await heard(server, /ready in/i, startMs))) throw new Error(`the dev server did not say it was ready within ${startMs / 1000} s`);
  const browser = start(edge(), ["--headless", "--disable-gpu", "--hide-scrollbars", "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync",
    "--force-device-scale-factor=1", "--remote-debugging-port=0", `--user-data-dir=${join(run, "edge")}`, "about:blank"]);
  const socket = await heard(browser, /DevTools listening on (ws:\/\/\S+)/, startMs);
  if (!socket) throw new Error(`Edge did not open its DevTools within ${startMs / 1000} s`);
  const tools = devtools(socket[1]!);
  await within(startMs, tools.open);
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
  tools.close();
} catch (fault) {
  missed.push(`the run: ${(fault as Error).message}`);
} finally {
  for (const child of [...started].reverse()) stop(child);   // Edge, then the dev server
}
try { rmSync(run, { recursive: true, force: true, maxRetries: 5 }); } catch (fault) { console.log(`left the run folder ${relative(process.cwd(), run)}: ${(fault as Error).message}`); }
for (const line of missed) console.log(`not captured: ${line}`);
console.log(`gallery: ${taken.length} of ${shots.length} pictures in ${relative(process.cwd(), out) || "."}`);
process.exit(taken.length === shots.length && missed.length === 0 ? 0 : 1);
