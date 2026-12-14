import assert from "node:assert/strict";
import { once } from "node:events";
import { existsSync, mkdirSync, mkdtempSync, rmSync } from "node:fs";
import { createServer, type Socket } from "node:net";
import { join } from "node:path";
import { test } from "node:test";
import { spawnTimed } from "../timed.mjs";

test("a command past its deadline is killed with its grandchildren, and one inside it answers as spawnSync does", { timeout: 60_000 }, async () => {
  const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
  mkdirSync(fixtures, { recursive: true });
  const dir = mkdtempSync(join(fixtures, "timed-"));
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
    rmSync(dir, { recursive: true, force: true });
  }
});
