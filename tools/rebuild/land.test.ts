// reads: tools/*-census.ts tools/decision-status.ts
import assert from "node:assert/strict";
import { spawn, spawnSync } from "node:child_process";
import { readFileSync, rmSync } from "node:fs";
import { join } from "node:path";
import { describe, test } from "node:test";
import { land, parseArgs, type Options } from "../land.ts";
import { doctrineDll } from "../rebuild-checks.ts";
import { runTimed } from "../timed.mjs";
import { commit, git, repository, write } from "./fixture.ts";

const scratch = await repository({ ".gitignore": "local/\n", "a.txt": "one\n" });
const trailer = "\n\nCo-Authored-By: Someone <s@example.com>";
const tool = (name: string) => join(import.meta.dirname, "..", name);

/** Lands rw/x with every command real but the checks: they pass, unless the test answers for them. */
function lands(main: string, options: Partial<Options> = {}, checks: (args: string[], env: NodeJS.ProcessEnv) => unknown = () => {}) {
  return land("rw/x", { main, start: async (cmd, args, how) => args[0] === tool("rebuild-checks.ts")
    ? { status: await checks(args, how.env!) === false ? 1 : 0, stdout: "green, as the checks end\n", stderr: "" } : runTimed(cmd, args, how), ...options });
}
const head = (dir: string) => git(dir, "rev-parse", "HEAD");
async function expected(tree: string) {
  const [candidate, content, line] = (await git(tree, "rev-parse", "HEAD", "HEAD^{tree}", "main")).split(/\r?\n/);
  return { candidate, tree: content, head: line, line: "main" };
}

// Each test has a repository of its own, so they share the time git takes.
describe("land", { concurrency: 4 }, () => {
  test("expected mode refuses drift before and during checks, even at the same tree", async () => {
    const { main, tree } = scratch();
    await commit(tree, "change" + trailer, { "a.txt": "candidate" });
    const proof = await expected(tree);
    for (const field of ["candidate", "tree", "head", "line"]) {
      const wrong = { ...proof, [field]: field === "line" ? "other" : "1".repeat(40) };
      assert.equal((await lands(main, { expected: wrong })).ok, false, field);
    }
    const drift = await lands(main, { expected: proof }, () => commit(tree, "later" + trailer));
    assert.match(drift.message, /during checks/);
    assert.equal(await head(main), proof.head);
    const next = await expected(tree);
    assert.notEqual(next.candidate, proof.candidate);
    assert.ok((await lands(main, { expected: next })).ok);
    assert.equal(await head(main), next.candidate);
  });

  test("expected mode never rebases and a partial expectation cannot select ordinary mode", async () => {
    const { main, tree } = scratch();
    await commit(tree, "change" + trailer, { new: "candidate" });
    await commit(main, "line", { "a.txt": "advanced" });
    const proof = await expected(tree);
    assert.equal(spawnSync(process.execPath, [tool("land.ts"), "rw/x", "--expected-candidate", proof.candidate], { cwd: main, timeout: 30_000 }).status, 2);
    assert.equal((await lands(main, { expected: proof })).ok, false);
    assert.deepEqual(await expected(tree), proof);
  });

  test("a rewind to another ancestor at the actual fast-forward cannot satisfy the old expectation", async () => {
    const { main, tree } = scratch();
    const ancestor = await head(main);
    await commit(main, "line");
    await git(tree, "merge", "-q", "--ff-only", "main");
    await commit(tree, "task" + trailer, { "a.txt": "new" });
    const proof = await expected(tree);
    let moved = false;
    const result = await lands(main, { expected: proof, start: async (cmd, args, how) => {
      if (args[0] === "update-ref") { await git(main, "update-ref", "refs/heads/main", ancestor, proof.head); moved = true; }
      return args[0] === tool("rebuild-checks.ts") ? { status: 0, stdout: "", stderr: "" } : runTimed(cmd, args, how);
    } });
    assert.ok(moved);
    assert.equal(result.ok, false);
    assert.equal(await head(main), ancestor);
    assert.equal(await git(main, "status", "--porcelain"), "");
  });

  // The land lock is the checks' lock by another name.
  const landLock = "main/.git/daoris-checks/land.lock";

  test("only the command admitted under Delivery's lock can use it, leaves it held through proof and does not hand it on", async () => {
    const { base, main, tree } = scratch();
    await commit(tree, "change" + trailer, { "a.txt": "new" });
    const proof = await expected(tree), lock = JSON.stringify({ pid: process.pid, branch: "rw/x", token: "held" });
    write(base, { [landLock]: lock });
    const delivery = [tool("land.ts"), "rw/x", "--expected-candidate", proof.candidate, "--expected-tree", proof.tree, "--expected-head", proof.head, "--line", "main"];
    const another = spawnSync(process.execPath, delivery, { cwd: main, encoding: "utf8", env: { ...process.env, DAORIS_LAND_LOCK: "another" }, timeout: 30_000 });
    assert.match(another.stdout, /different holder/);
    assert.equal((await lands(main, { lockToken: "held" })).ok, false, "only an expected land borrows");
    const result = await lands(main, { expected: proof, lockToken: "held" }, (_, env) => "DAORIS_LAND_LOCK" in env && env.DAORIS_LAND_LOCK === undefined);
    assert.ok(result.ok, result.message);
    assert.equal(readFileSync(join(base, landLock), "utf8"), lock);
    assert.equal(await git(main, "status", "--porcelain"), "");
    assert.equal(await head(main), proof.candidate);
  });

  test("a land lock whose holder is gone is taken over, and one held by a live land refuses naming it", async () => {
    const { base, main } = scratch();
    write(base, { [landLock]: JSON.stringify({ pid: spawnSync(process.execPath, ["-e", ""], { timeout: 30_000 }).pid, branch: "rw/dead" }) });
    assert.ok((await lands(main)).ok);
    write(base, { [landLock]: JSON.stringify({ pid: process.pid, branch: "rw/other" }) });
    assert.match((await lands(main)).message, /land lock.*rw\/other/);
  });

  test("a matching expectation cannot automate an empty or configuration change", async () => {
    const { main, tree } = scratch();
    const before = await head(main);
    await commit(tree, "empty" + trailer);
    assert.equal((await lands(main, { expected: await expected(tree) })).ok, false);
    await commit(tree, "configuration" + trailer, { "daoris.json": "{}" });
    assert.equal((await lands(main, { expected: await expected(tree) })).ok, false);
    assert.equal(await head(main), before);
  });

  // A unit declared in the main checkout's tools/units.json, so the land tool knows production from tests.
  const unit = { "tools/units.json": JSON.stringify({ units: [{ id: "u", paths: ["src/U/"], tests: ["tests/U.Tests/"], ceiling: { production: 100, tests: 100 } }], cutOvers: [] }) };

  test("a slice whose first commit touches production is refused: its tests come first, or a reason is given", async () => {
    const { main, tree } = scratch();
    await commit(main, "units" + trailer, unit);
    await commit(tree, "feat: code" + trailer, { "src/U/a.cs": "code\n" });
    await commit(tree, "test: t" + trailer, { "tests/U.Tests/t.cs": "test\n" });
    assert.match((await lands(main)).message, /tests first.*src\/U\/a\.cs/);
    assert.ok((await lands(main, { waiveTestsFirst: "a move" })).ok);
  });

  test("a branch with its tests first lands, and nothing is asked of git twice", async () => {
    const { main, tree } = scratch();
    await commit(main, "units" + trailer, unit);
    await git(tree, "merge", "-q", "--ff-only", "main");
    await commit(tree, "test: t" + trailer, { "tests/U.Tests/t.cs": "test\n" });
    await commit(tree, "feat: code" + trailer, { "src/U/a.cs": "code\n" });
    const asked: string[] = [];
    const r = await lands(main, { start: async (cmd, args, how) => {
      asked.push(how.cwd + " " + args.join(" "));
      return cmd === "git" ? runTimed(cmd, args, how) : { status: 0, stdout: "green, as the checks end\n", stderr: "" };
    } });
    assert.match(r.message, /^checks: green, as the checks end\nlanded:\n[0-9a-f]{10} feat: code\n[0-9a-f]{10} test: t\nu /);
    assert.deepEqual(asked, [...new Set(asked)]);
  });

  test("a dirty main checkout, or one on another branch, refuses", async () => {
    const { main } = scratch();
    write(main, { "a.txt": "dirty\n" });
    assert.match((await lands(main)).message, /uncommitted/);
    await git(main, "checkout", "-q", "-f", "-b", "other");
    assert.match((await lands(main)).message, /not on main/);
  });

  test("a worktree with uncommitted files refuses, so the checks never judge what main would not get", async () => {
    const { main, tree } = scratch();
    write(tree, { "new.txt": "forgotten\n" });
    assert.match((await lands(main)).message, /worktree .* uncommitted/);
  });

  test("a branch that already holds main lands as it stands, its merges not replayed", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: branch" + trailer, { "a.txt": "branch\n" });
    await commit(main, "main change" + trailer, { "a.txt": "main\n" });
    await git(tree, "merge", "-q", "-X", "ours", "-m", "merge main" + trailer, "main");   // a replay of "feat: branch" onto main would conflict
    const r = await lands(main);
    assert.ok(r.ok, r.message);
    assert.equal(await head(main), await head(tree));
  });

  test("a branch without a worktree refuses", async () => {
    assert.match((await land("rw/none", { main: scratch().main })).message, /no worktree/);
  });

  test("a commit without the Co-Authored-By line refuses and names it", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: bare", { "b.txt": "b\n" });
    await commit(tree, "a different message\n\nsecond paragraph" + trailer, { "b.txt": "later" });
    assert.match((await lands(main)).message, /feat: bare.*no Co-Authored-By/);
  });

  test("a branch behind main is rebased and lands, and a conflict aborts and names the files", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: branch" + trailer, { "b.txt": "branch\n" });
    await commit(main, "main change" + trailer, { "c.txt": "main\n" });
    assert.ok((await lands(main)).ok);
    assert.equal(await head(main), await head(tree));
    await commit(tree, "feat: more" + trailer, { "a.txt": "branch\n" });
    await commit(main, "main again" + trailer, { "a.txt": "main\n" });
    assert.match((await lands(main)).message, /conflicts in: a\.txt/);
    assert.equal(await git(tree, "status", "--porcelain"), "");
  });

  test("red checks refuse, a dry run lands nothing, green checks fast-forward main, and only --recheck asks for a fresh run", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: b" + trailer, { "b.txt": "b\n" });
    const before = await head(main), asked: boolean[] = [];
    assert.match((await lands(main, {}, () => false)).message, /checks are red/);
    assert.match((await lands(main, { dryRun: true, recheck: true }, (args) => { asked.push(args.includes("--recheck")); })).message, /dry run/);
    assert.equal(await head(main), before);
    const r = await lands(main, {}, (args) => { asked.push(args.includes("--recheck")); });
    assert.ok(r.ok, r.message);
    assert.deepEqual(asked, [true, false]);
    assert.equal(await head(main), await head(tree));
    assert.equal(readFileSync(join(main, "b.txt"), "utf8"), "b\n");
  });

  test("what lands is the sha the land judged: a branch that moves meanwhile does not land its late commit", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: b" + trailer, { "b.txt": "b\n" });
    const judged = await head(tree);
    const r = await lands(main, {}, () => commit(tree, "late" + trailer, { "c.txt": "c" }));
    assert.ok(r.ok, r.message);
    assert.equal(await head(main), judged);
  });

  test("the branch's messages go through the private-name check, which is built where no run has built it", async () => {
    const { main, tree } = scratch();
    await commit(tree, "feat: b" + trailer, { "src/Daoris.Doctrine/Daoris.Doctrine.csproj": "<Project/>", ".gitignore": "local/\nbin/\n" });
    await commit(tree, "names someone" + trailer);
    const said: string[] = [];
    const answering = (names: number, build = 0): Partial<Options> => ({ start: async (cmd, args, how) => {
      if (cmd !== "dotnet") return cmd === "git" ? runTimed(cmd, args, how) : { status: 0, stdout: "", stderr: "" };
      said.push(args[0] === "build" ? "build " + args[1].replaceAll("\\", "/") : readFileSync(args[args.indexOf("--message") + 1], "utf8"));
      return { status: args[0] === "build" ? build : names, stdout: "", stderr: "" };
    } });
    assert.match((await lands(main, answering(0, 1))).message, /name check did not build/);
    assert.match((await lands(main, answering(1))).message, /commit message names something private/);
    write(tree, { [doctrineDll]: "" });
    assert.ok((await lands(main, answering(0))).ok);
    const messages = ["names someone" + trailer + "\n", "feat: b" + trailer + "\n"].join("\n");
    assert.deepEqual(said, ["build src/Daoris.Doctrine", "build src/Daoris.Doctrine", messages, messages]);
  });

  /** A remote that holds main. */
  async function pushes() {
    const { base, main, tree } = scratch(), remote = join(base, "origin.git");
    await git(main, "clone", "-q", "--bare", main, remote);
    await git(main, "remote", "add", "origin", remote);
    await commit(tree, "change" + trailer, { new: "candidate" });
    return { main, remote, proof: await expected(tree) };
  }

  test("Delivery's declared command puts --push before the branch and the expected form still lands and pushes", async () => {
    const { main, remote, proof } = await pushes();
    const call = ["--push", "rw/x", "--expected-candidate", proof.candidate, "--expected-tree", proof.tree, "--expected-head", proof.head, "--line", "main"];
    const parsed = parseArgs(call);
    assert.ok(!("usage" in parsed));
    assert.deepEqual([parsed.push, parsed.branch, parsed.expected], [true, "rw/x", proof]);
    const r = await lands(main, { expected: parsed.expected, push: parsed.push });
    assert.ok(r.ok, r.message);
    assert.equal(await git(remote, "rev-parse", "main"), proof.candidate);
    for (const wrong of [[...call, "--extra"], ["--push", "--push", ...call.slice(1)], call.slice(0, 4)]) assert.ok("usage" in parseArgs(wrong));
  });

  test("the plain form with --push parses with push true, and a refused push after the land says so with main moved", async () => {
    const plain = parseArgs(["rw/x", "--push"]);
    assert.ok(!("usage" in plain) && plain.push && plain.branch === "rw/x" && plain.expected === undefined);
    const { main, remote, proof } = await pushes();
    write(remote, { "hooks/pre-receive": "#!/bin/sh\nexit 1\n" });
    const result = await lands(main, { expected: proof, push: true });
    assert.equal(result.ok, false);
    assert.match(result.message, /landed locally, push failed/);
    assert.equal(await head(main), proof.candidate);
  });

  // The two tools as they are run, on a repository whose one tool test marks each run of itself.
  test("two runs at once and the land after them do the work once", async () => {
    const { base, main, tree } = scratch(), lock = "main/.git/daoris-checks/run.lock";
    await commit(tree, "checks" + trailer, {
      ".gitignore": "local/\nmarks\n", "tools/units.json": JSON.stringify({ units: [], cutOvers: [], sleeps: 0 }), "docs/decisions/D1.md": "## D1 — One (2026-12-22)\n",
      "tools/rebuild/a.test.mjs": `import { appendFileSync } from "node:fs"; appendFileSync(${JSON.stringify(join(base, "marks"))}, "ran ");`,
    });
    spawnSync(process.execPath, [tool("decision-status.ts")], { cwd: tree, timeout: 30_000 });
    await commit(tree, "the index" + trailer);
    // Each finds the lock held, so both have planned the whole work before either starts.
    write(base, { [lock]: JSON.stringify({ pid: process.pid, branch: "busy" }) });
    let waiting = 0;
    const own = await Promise.all([1, 2].map(async () => {
      const run = spawn(process.execPath, [tool("rebuild-checks.ts")], { cwd: tree, stdio: ["ignore", "pipe", "inherit"], env: { ...process.env, DAORIS_CHECKS_WAIT_MS: "60000" }, timeout: 120_000 });
      let said = "";
      for await (const part of run.stdout.setEncoding("utf8")) { if (!said && ++waiting === 2) rmSync(join(base, lock)); said += part; }
      return said;
    }));
    assert.deepEqual(own.map((said) => said.match(/^green in .* (\d of 6) suites run$/m)?.[1]).sort(), ["0 of 6", "6 of 6"], own.join("\n"));
    const landed = spawnSync(process.execPath, [tool("land.ts"), "rw/x"], { cwd: main, encoding: "utf8", timeout: 120_000 });
    assert.equal(landed.status, 0, landed.stdout + landed.stderr);
    assert.match(landed.stdout, /^checks: green in .* 0 of 6 suites run\nlanded:/);
    assert.equal(await head(main), await head(tree));
    assert.equal(readFileSync(join(base, "marks"), "utf8"), "ran ");
    assert.deepEqual([main, tree].map((dir) => readFileSync(join(dir, "local/land/verdicts.jsonl"), "utf8").match(/"verdict":"green"/g)?.length), [1, 2]);
  });
});
