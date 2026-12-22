// Lands one branch on main in the main checkout. See docs/rebuild/00-loop-kit.md.
import { spawnSync } from "node:child_process";
import { spawnTimed } from "./timed.mjs";
import { appendFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { census, format, isProductionFile, loadConfig } from "./size-census.ts";
import { copyCarried } from "./worktree-setup.mjs";
import { acquireLock, checksVersion, findReceipt, mergeBase, treeOf } from "./receipt.ts";
import { doctrineDll } from "./rebuild-checks.ts";

type Expected = { candidate: string; tree: string; head: string; line: string };
export type Options = { main: string; dryRun?: boolean; push?: boolean; checks?: string[]; waiveTestsFirst?: string; recheck?: boolean; expected?: Expected };

export function land(branch: string, o: Options): { ok: boolean; message: string } {
  const main = resolve(o.main);
  mkdirSync(join(main, "local", "land"), { recursive: true });
  const logFile = join(main, "local", "land", `${branch.replaceAll("/", "-")}.log`);
  const run = (cmd: string[], cwd: string, timeout = 120_000) => {
    // A fast-forward that deletes thousands of files prints a line each; the default 1 MB buffer killed git mid-checkout.
    // Local ref and object queries have no program tree to supervise. Keep the tree timer for hooks, transport and checks.
    const spawn = cmd[0] === "git" && ["rev-parse", "symbolic-ref", "merge-base", "log", "diff-tree"].includes(cmd[1]) ? spawnSync : spawnTimed;
    const r = spawn(cmd[0], cmd.slice(1), { cwd, encoding: "utf8", timeout, maxBuffer: 256 * 1024 * 1024,
      env: { ...process.env, DAORIS_LAND_LOCK: undefined } });
    const out = ((r.stdout ?? "") + (r.stderr ?? "")).trim();
    appendFileSync(logFile, `$ ${cmd.join(" ")}\n${out.replaceAll("\0", "\n")}\n`);
    return { ok: r.status === 0, out, stdout: r.stdout ?? "" };
  };
  const git = (cwd: string, ...args: string[]) => run(["git", ...args], cwd);
  const refuse = (message: string) => ({ ok: false, message });

  if (git(main, "rev-parse", "--abbrev-ref", "HEAD").out !== "main") return refuse("the main checkout is not on main");
  if (git(main, "status", "--porcelain").out !== "") return refuse("the main checkout has uncommitted changes");

  const listing = git(main, "worktree", "list", "--porcelain").out.split(/\r?\n\r?\n/);
  const block = listing.find((b) => b.split(/\r?\n/).includes(`branch refs/heads/${branch}`));
  const worktree = block?.match(/^worktree (.+)$/m)?.[1];
  if (!worktree) return refuse(`branch ${branch} has no worktree`);
  if (git(worktree, "status", "--porcelain").out !== "") return refuse(`the worktree ${worktree} has uncommitted changes; the checks would judge files main never gets`);

  // One land at a time: the checks' lock by another name, so a killed land's lock is taken over and a live one refuses at once.
  let release: () => void;
  try {
    release = acquireLock(main, { name: "land", branch, waitMs: 0, token: o.expected && process.env.DAORIS_LAND_LOCK });
  } catch (e) { return refuse((e as Error).message); }
  try { return landLocked(); } finally { release(); }

  // Check the named refs as well as both checkouts. Checks can move a branch
  // even without changing a single file in the checked tree.
  function matches(proof: Expected) {
    const same = (cwd: string, value: string, ...args: string[]) => {
      const result = git(cwd, ...args);
      return result.ok && result.out.replaceAll("\r\n", "\n") === value;
    };
    const base = git(main, "rev-parse", "HEAD^{tree}");
    return base.ok && base.out !== proof.tree && proof.line === "main" && branch !== "main" &&
      [proof.candidate, proof.tree, proof.head].every(id => /^(?:[0-9a-f]{40}|[0-9a-f]{64})$/.test(id)) &&
      same(worktree!, "refs/heads/" + branch, "symbolic-ref", "HEAD") &&
      same(worktree!, proof.candidate + "\n" + proof.tree, "rev-parse", "HEAD", "HEAD^{tree}") &&
      same(main, "refs/heads/main", "symbolic-ref", "HEAD") &&
      same(main, proof.head, "rev-parse", "HEAD") &&
      same(main, "", "status", "--porcelain") && same(worktree!, "", "status", "--porcelain") &&
      git(main, "merge-base", "--is-ancestor", proof.head, proof.candidate).ok &&
      git(main, "diff", "--no-renames", "--quiet", proof.head, proof.candidate, "--", ":(icase)daoris.json", ":(icase)daoris.lock").ok;
  }

  function landLocked() {
  const expected = o.expected;
  if (expected && !matches(expected)) return refuse("expected candidate, tree or destination changed, or requires a person");
  if (o.push) {
    if (!git(main, "fetch", "origin", "main").ok) return refuse(`could not fetch origin; see ${logFile}`);
    if (!git(main, "merge-base", "--is-ancestor", "origin/main", "main").ok) return refuse("origin/main has commits main lacks; bring main up to date first");
  }

  const holdsMain = !!expected || git(worktree, "merge-base", "--is-ancestor", "main", "HEAD").ok;
  // A fast-forward can reuse the builder's run only from the same merge base and with the same checks.
  const receipt = holdsMain && !o.recheck ? findReceipt(worktree, {
    tree: treeOf(worktree), base: mergeBase(worktree), version: checksVersion(main),
  }) : null;
  if (!holdsMain && !git(worktree, "rebase", "main").ok) {
    const files = git(worktree, "diff", "--name-only", "--diff-filter=U").out.split(/\r?\n/).filter(Boolean);
    git(worktree, "rebase", "--abort");
    return refuse(`rebase onto main conflicts in: ${files.join(", ")}`);
  }
  // What is judged is this sha, and what lands is this sha: a branch that moves during the checks lands nothing unchecked.
  const tip = expected?.candidate ?? git(worktree, "rev-parse", "HEAD").out;

  // Read each message once. The same bodies go to the name check, without the commit ids.
  const history = git(worktree, "log", "-z", "--format=%H%x00%B", `main..${tip}`);
  if (!history.ok) return refuse(history.out);
  const fields = history.stdout.split("\0");
  const bodies: string[] = [];
  let first: string | undefined;
  for (let i = 0; i + 1 < fields.length; i += 2) {
    const body = fields[i + 1];
    first = fields[i];
    if (!/^Co-Authored-By:/im.test(body))
      return refuse(`commit ${first.slice(0, 10)} (${body.split(/\r?\n/, 1)[0]}) has no Co-Authored-By line`);
    bodies.push(body);
  }

  // Only a production change in the opening commit can violate tests first.
  if (first && existsSync(join(main, "tools", "units.json"))) {
    const files = git(worktree, "diff-tree", "-z", "--no-commit-id", "--name-only", "-r", "--root", first);
    if (!files.ok) return refuse(files.out);
    const touched = files.stdout.split("\0").filter(isProductionFile(loadConfig(main)));
    if (touched.length && !o.waiveTestsFirst)
      return refuse(`tests first: the branch's first commit touches production files (${touched.join(", ")}); commit the tests alone first, or land with --waive-tests-first "<why>"`);
    if (touched.length) appendFileSync(logFile, `tests first waived: ${o.waiveTestsFirst}\n`);
  }

  // Land already decided whether to reuse. A rebase or --recheck must reach the actual checks.
  const checks = o.checks ?? [process.execPath, join(import.meta.dirname, "rebuild-checks.ts"), "--recheck"];
  const verdicts = join(main, "local", "land", "verdicts.jsonl");
  // The files git does not keep that the checks need (the private-name scan's list), as the repository declares them for every copy.
  appendFileSync(logFile, copyCarried(main, worktree) + "\n");
  const reused = receipt ? `checks: reused the receipt made ${receipt.madeAt} on ${receipt.branch}` : "";
  appendFileSync(logFile, reused + "\n");
  if (!receipt && !run([...checks, "--dir", worktree, "--verdicts", verdicts], main, 30 * 60_000).ok) return refuse(`checks are red; see ${logFile}`);
  // A leak in a commit message needs a history rewrite: the branch's messages go through the private-name scan as well.
  const doctrine = join(worktree, doctrineDll);
  if (!o.checks && existsSync(doctrine)) {
    const messages = join(worktree, "local", "land-messages.txt");
    mkdirSync(join(worktree, "local"), { recursive: true });
    writeFileSync(messages, bodies.join("\n"));
    if (!run(["dotnet", doctrine, "check", "names", "--message", messages], worktree, 120_000).ok) return refuse(`a commit message names something private; see ${logFile}`);
  }
  if (expected && !matches(expected)) return refuse("expected candidate, tree or destination changed during checks");
  if (o.dryRun) return { ok: true, message: "dry run: checks green, nothing landed" };

  const before = expected?.head ?? git(main, "rev-parse", "HEAD").out;
  if (expected) {
    // Compare the named line in Git's ref transaction. A rewind can still be an ancestor.
    if (!git(main, "update-ref", "--no-deref", "refs/heads/main", tip, before).ok)
      return refuse(`main changed at the fast-forward; see ${logFile}`);
    // Refresh only the old checkout. A two-tree update refuses to overwrite intervening edits.
    if (git(main, "symbolic-ref", "HEAD").out !== "refs/heads/main" || git(main, "rev-parse", "HEAD").out !== tip ||
        !git(main, "read-tree", "-u", "-m", before, tip).ok)
      return refuse(`main moved but its checkout needs attention; see ${logFile}`);
  } else if (!git(main, "merge", "--ff-only", "--quiet", tip).ok) return refuse(`main would not fast-forward; see ${logFile}`);
  if (o.push && !git(main, "push", "origin", "main").ok) return refuse(`landed locally, push failed; see ${logFile}`);
  const range = git(main, "log", "--oneline", `${before}..HEAD`).out;
  let rows = "(no census)";
  try { const c = census(main); rows = format(c.rows, c.total); } catch { /* a checkout without units.json */ }
  return { ok: true, message: `${reused ? reused + "\n" : ""}landed:\n${range}\n${rows}` };
  }
}

const expectedUsage = "usage: node tools/land.ts [--push] <branch> --expected-candidate <commit> --expected-tree <tree> --expected-head <head> --line main";
const plainUsage = "usage: node tools/land.ts <branch> [--dry-run] [--push] [--recheck] [--waive-tests-first \"<why>\"]";

/// The command line. Delivery's form is the declared command's own arguments (here only `--push`), then the branch and the four
/// expected values; any other extra argument is refused.
export function parseArgs(args: string[]): { usage: string } | { branch: string; expected?: Expected; push: boolean; dryRun: boolean; recheck: boolean; waive?: string } {
  const flags = ["--expected-candidate", "--expected-tree", "--expected-head", "--line"];
  const push = args.includes("--push");
  let expected: Expected | undefined;
  if (args.some(a => a.startsWith("--expected") || a.startsWith("--line"))) {
    const rest = args.filter(a => a !== "--push");
    if (args.length - rest.length > 1 || rest.length !== 9 || rest[0].startsWith("-") || flags.some((f, i) => rest[1 + i * 2] !== f || !rest[2 + i * 2] || rest[2 + i * 2].startsWith("-")))
      return { usage: expectedUsage };
    expected = { candidate: rest[2], tree: rest[4], head: rest[6], line: rest[8] };
  }
  const w = args.indexOf("--waive-tests-first");
  const waive = w >= 0 ? args[w + 1] : undefined;
  const branch = args.find((a, i) => !a.startsWith("--") && !(w >= 0 && i === w + 1));
  if (!branch) return { usage: plainUsage };
  return { branch, expected, push, dryRun: args.includes("--dry-run"), recheck: args.includes("--recheck"), waive };
}

if (import.meta.main) {
  const p = parseArgs(process.argv.slice(2));
  if ("usage" in p) { console.log(p.usage); process.exit(2); }
  const root = spawnSync("git", ["rev-parse", "--show-toplevel"], { encoding: "utf8", timeout: 30_000 }).stdout.trim();
  const r = land(p.branch, { main: root || process.cwd(), expected: p.expected, dryRun: p.dryRun, push: p.push, recheck: p.recheck, waiveTestsFirst: p.waive });
  console.log(r.message);
  process.exit(r.ok ? 0 : 1);
}
