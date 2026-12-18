import assert from "node:assert/strict";
import { once } from "node:events";
import { existsSync } from "node:fs";
import { createServer, type Socket } from "node:net";
import { join } from "node:path";
import { test } from "node:test";
import { spawn } from "node:child_process";
import { killHolding, spawnTimed } from "../timed.mjs";
import { fixture } from "./fixture.ts";

test("a command past its deadline is killed with its grandchildren, and one inside it answers as spawnSync does", { timeout: 60_000 }, async () => {
  const dir = fixture("timed");
  const up = join(dir, "up"), lived = join(dir, "lived");
  const server = createServer();
  const signal = AbortSignal.timeout(45_000);
  let socket: Socket | undefined;
  try {
    server.listen(0, "127.0.0.1");
    await once(server, "listening", { signal });
    // The grandchild holds a connection until it ends, so the connection closing is the fact that it ended, however long
    // the kill took on a loaded machine, and it marks that it lived to its own end before ending; the parent marks it up
    // only once it is connected, before the deadline. On Windows node puts the children it spawns in a job that ends them
    // with it; detached, the grandchild stays out of that job, as a test host `dotnet test` starts does, and only a kill
    // that walks the tree ends it.
    const { port } = server.address() as { port: number };
    const grandchild = `require("net").connect(${port}, "127.0.0.1", () => console.log("up")); setTimeout(() => { require("fs").writeFileSync(${JSON.stringify(lived)}, "1"); process.exit(); }, 30000)`;
    const parent = `const g = require("child_process").spawn(process.execPath, ["-e", ${JSON.stringify(grandchild)}], { stdio: ["ignore", "pipe", "ignore"], detached: process.platform === "win32" }); g.stdout.once("data", () => require("fs").writeFileSync(${JSON.stringify(up)}, "1")); setTimeout(() => {}, 60000)`;
    const late = spawnTimed(process.execPath, ["-e", parent], { timeout: 10_000, encoding: "utf8" });
    assert.equal(late.status, 124);
    assert.equal(existsSync(up), true, "the grandchild was not up before the deadline, so nothing was tested");
    [socket] = await once(server, "connection", { signal }) as [Socket];
    socket.on("error", () => {}).resume();
    server.close();
    await once(server, "close", { signal });
    assert.equal(existsSync(lived), false, "the grandchild outlived the deadline");

    const fine = spawnTimed(process.execPath, ["-e", "console.log('hi'); process.exit(3)"], { timeout: 10_000, encoding: "utf8" });
    assert.deepEqual([fine.status, fine.stdout.trim()], [3, "hi"]);
  } finally {
    socket?.destroy();
    if (server.listening) server.close();
  }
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
