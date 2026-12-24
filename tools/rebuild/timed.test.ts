import assert from "node:assert/strict";
import { once } from "node:events";
import { existsSync } from "node:fs";
import { createServer, type Socket } from "node:net";
import { join } from "node:path";
import { test } from "node:test";
import { spawn } from "node:child_process";
import { killHolding, runTimed } from "../timed.mjs";
import { fixture } from "./fixture.ts";

test("a command past its deadline is killed with its grandchildren", { timeout: 60_000 }, async () => {
  const dir = fixture("timed");
  const up = join(dir, "up"), lived = join(dir, "lived");
  const server = createServer();
  const signal = AbortSignal.timeout(45_000);
  let socket: Socket | undefined;
  try {
    server.listen(0, "127.0.0.1");
    await once(server, "listening", { signal });
    const connected = once(server, "connection", { signal }).then(([made]) => (made as Socket).on("error", () => {}).resume());
    // The grandchild holds a connection until it ends, so the connection closing is the fact that it ended, however long
    // the kill took on a loaded machine, and it marks that it lived to its own end before ending; the parent marks it up
    // only once it is connected, before the deadline. On Windows node puts the children it spawns in a job that ends them
    // with it; detached, the grandchild stays out of that job, as a test host `dotnet test` starts does, and only a kill
    // that walks the tree ends it.
    const { port } = server.address() as { port: number };
    const grandchild = `require("net").connect(${port}, "127.0.0.1", () => console.log("up")); setTimeout(() => { require("fs").writeFileSync(${JSON.stringify(lived)}, "1"); process.exit(); }, 30000)`;
    const parent = `const g = require("child_process").spawn(process.execPath, ["-e", ${JSON.stringify(grandchild)}], { stdio: ["ignore", "pipe", "ignore"], detached: process.platform === "win32" }); g.stdout.once("data", () => require("fs").writeFileSync(${JSON.stringify(up)}, "1")); setTimeout(() => {}, 60000)`;
    const late = await runTimed(process.execPath, ["-e", parent], { timeout: 10_000 });
    assert.equal(late.status, 124);
    assert.match(late.stderr, /timed out after 10000 ms/);
    assert.equal(existsSync(up), true, "the grandchild was not up before the deadline, so nothing was tested");
    socket = await connected;
    server.close();
    await once(server, "close", { signal });
    assert.equal(existsSync(lived), false, "the grandchild outlived the deadline");
  } finally {
    socket?.destroy();
    if (server.listening) server.close();
  }
});

test("a command answers its own status and all it said, on both streams and past any buffer, or that it could not start", { timeout: 60_000 }, async () => {
  const long = await runTimed(process.execPath, ["-e", "console.error('why'); process.stdout.write('é'.repeat(3_000_000), () => process.exit(3))"], { timeout: 30_000 });
  assert.deepEqual([long.status, long.stdout.length, long.stdout.replaceAll("é", ""), long.stderr.trim()], [3, 3_000_000, "", "why"]);
  const none = await runTimed("no-such-program-anywhere", [], { timeout: 30_000 });
  assert.equal(none.status, 127);
  assert.match(none.stderr, /no-such-program-anywhere/);
});

test("a process left behind with the command's output open does not keep the command from answering", { timeout: 60_000 }, async (t) => {
  t.mock.timers.enable({ apis: ["setTimeout"] });
  // It inherits the output and outlives its parent, as a build server does.
  const parent = `const left = require("child_process").spawn(process.execPath, ["-e", "setInterval(() => {}, 1000)"], { stdio: "inherit", detached: true }); left.unref(); console.log(left.pid)`;
  let answer: { status: number; stdout: string } | undefined;
  void runTimed(process.execPath, ["-e", parent], { timeout: 2 ** 31 - 1 }).then((said) => { answer = said; });
  // The clock moves a grace at a time, whenever the events that are due have run: it can only end what waits on the grace.
  while (!answer) { await new Promise((done) => setImmediate(done)); t.mock.timers.tick(5_000); }
  assert.equal(answer.status, 0);
  process.kill(Number(answer.stdout));   // it lived, or this throws
});

test("every process whose command line holds a run's own folder ends, and others live on", { timeout: 60_000 }, async () => {
  const dir = fixture("holding");
  const signal = AbortSignal.timeout(45_000);
  const servers = [createServer(), createServer()];
  const spawned: number[] = [];
  const sockets: Socket[] = [];
  try {
    // Each process holds a connection to its own server until it ends, so that connection closing is the fact it ended.
    for (const [i, folder] of ["edge", "other"].entries()) {
      servers[i].listen(0, "127.0.0.1");
      await once(servers[i], "listening", { signal });
      const { port } = servers[i].address() as { port: number };
      const holder = `require("net").connect(${port}, "127.0.0.1"); setTimeout(() => process.exit(), 50000)`;
      spawned.push(spawn(process.execPath, ["-e", holder, "--", `--user-data-dir=${join(dir, folder)}`], { stdio: "ignore", detached: true }).pid!);
      const [socket] = await once(servers[i], "connection", { signal }) as [Socket];
      sockets.push(socket.on("error", () => {}).resume());
    }
    killHolding(`--user-data-dir=${join(dir, "edge")}`);
    await new Promise((done) => sockets[0].once("close", done));   // a killed process resets its connection: close follows the error
    assert.equal(sockets[1].closed, false, "a process on another folder ended too");
  } finally {
    for (const pid of spawned) try { process.kill(pid); } catch { /* it ended already */ }
    for (const socket of sockets) socket.destroy();
    for (const server of servers) if (server.listening) server.close();
  }
});
