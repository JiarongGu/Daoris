// Lands one branch on main in the main checkout. See docs/rebuild/00-loop-kit.md.
import { spawnSync } from "node:child_process";
import { appendFileSync, existsSync, mkdirSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { acquireLock } from "./receipt.ts";
import { buildOptions, doctrineDll, type Run } from "./rebuild-checks.ts";
import { census, format, isProductionFile, loadConfig } from "./size-census.ts";
import { runTimed } from "./timed.mjs";
import { copyCarried } from "./worktree-setup.mjs";

type Expected = { candidate: string; tree: string; head: string; line: string };
/** lockToken: the hold Delivery took for this land, which its command may use and leaves in place. start: how a command runs. */
export type Options = { main: string; dryRun?: boolean; push?: boolean; waiveTestsFirst?: string; recheck?: boolean; expected?: Expected; lockToken?: string; start?: Run };
type Landing = { ok: boolean; message: string };

export async function land(branch: string, o: Options): Promise<Landing> {
  const main = resolve(o.main), { expected, start = runTimed } = o;
  mkdirSync(join(main, "local", "land"), { recursive: true });
  const logFile = join(main, "local", "land", `${branch.replaceAll("/", "-")}.log`);
  const log = (text: string) => appendFileSync(logFile, text + "\n");
  async function run(cmd: string[], cwd: string, timeout = 120_000) {
    const r = await start(cmd[0], cmd.slice(1), { cwd, timeout, env: { ...process.env, DAORIS_LAND_LOCK: undefined } });
    const out = (r.stdout + r.stderr).trim();
    log(`$ ${cmd.join(" ")}\n${out.replaceAll("\0", "\n")}`);
    return { ok: r.status === 0, out, stdout: r.stdout };
  }
  const git = (cwd: string, ...args: string[]) => run(["git", ...args], cwd);
  /** Where a checkout stands, read at once: its branch, its commit and whether it holds anything uncommitted. */
  async function standing(cwd: string) {
    const { ok, stdout } = await git(cwd, "status", "--porcelain=v2", "--branch");
    const named = (key: string) => stdout.match(new RegExp(`^# branch\\.${key} (.+)$`, "m"))?.[1] ?? "";
    return { branch: named("head"), head: named("oid"), dirty: !ok || /^[^#\r\n]/m.test(stdout) };
  }
  const refuse = (message: string): Landing => ({ ok: false, message });

  // One land at a time: the checks' lock by another name, so a killed land's lock is taken over and a live one refuses at once.
  let release: () => void;
  try { release = acquireLock(main, { name: "land", branch, waitMs: 0, token: expected && o.lockToken }); } catch (e) { return refuse((e as Error).message); }
  try { return await landLocked(); } finally { release(); }

  async function landLocked(): Promise<Landing> {
    const home = await standing(main);
    if (home.branch !== "main") return refuse("the main checkout is not on main");
    if (home.dirty) return refuse("the main checkout has uncommitted changes");
    const listed = (await git(main, "worktree", "list", "--porcelain")).out.split(/\r?\n\r?\n/);
    const worktree = listed.find((block) => block.split(/\r?\n/).includes(`branch refs/heads/${branch}`))?.match(/^worktree (.+)$/m)?.[1];
    const work = worktree && await standing(worktree);
    if (!work || work.branch !== branch) return refuse(`branch ${branch} has no worktree`);
    if (work.dirty) return refuse(`the worktree ${worktree} has uncommitted changes; the checks would judge files main never gets`);
    if (expected && !(await matches(expected, home.head, work.head, worktree))) return refuse("expected candidate, tree or destination changed, or requires a person");

    if (o.push) {
      if (!(await git(main, "fetch", "origin", "main")).ok) return refuse(`could not fetch origin; see ${logFile}`);
      if (!(await git(main, "merge-base", "--is-ancestor", "origin/main", "main")).ok) return refuse("origin/main has commits main lacks; bring main up to date first");
    }
    // What is judged is this sha, and what lands is this sha: a branch that moves during the checks lands nothing unchecked.
    let tip = work.head;
    if (!expected && !(await git(worktree, "merge-base", "--is-ancestor", home.head, tip)).ok) {
      if (!(await git(worktree, "rebase", home.head)).ok) {
        const files = (await git(worktree, "diff", "--name-only", "--diff-filter=U")).out.split(/\r?\n/).filter(Boolean);
        await git(worktree, "rebase", "--abort");
        return refuse(`rebase onto main conflicts in: ${files.join(", ")}`);
      }
      tip = (await git(worktree, "rev-parse", "HEAD")).out;
    }

    // Read each message once, the opening commit last. The same bodies go to the name check, without the commit ids.
    const history = await git(worktree, "log", "-z", "--format=%H%x00%B", `${home.head}..${tip}`);
    if (!history.ok) return refuse(history.out);
    const fields = history.stdout.split("\0"), commits: { sha: string; body: string; subject: string }[] = [];
    for (let i = 0; i + 1 < fields.length; i += 2) commits.push({ sha: fields[i], body: fields[i + 1], subject: fields[i + 1].split(/\r?\n/, 1)[0] });
    const bare = commits.find(({ body }) => !/^Co-Authored-By:/im.test(body));
    if (bare) return refuse(`commit ${bare.sha.slice(0, 10)} (${bare.subject}) has no Co-Authored-By line`);

    // Only a production change in the opening commit can violate tests first.
    const first = commits.at(-1)?.sha;
    if (first && existsSync(join(main, "tools", "units.json"))) {
      const files = await git(worktree, "diff-tree", "-z", "--no-commit-id", "--name-only", "-r", "--root", first);
      if (!files.ok) return refuse(files.out);
      const touched = files.stdout.split("\0").filter(isProductionFile(loadConfig(main)));
      if (touched.length && !o.waiveTestsFirst)
        return refuse(`tests first: the branch's first commit touches production files (${touched.join(", ")}); commit the tests alone first, or land with --waive-tests-first "<why>"`);
      if (touched.length) log(`tests first waived: ${o.waiveTestsFirst}`);
    }

    // The files git does not keep that the checks need (the private-name scan's list), as the repository declares them for every copy.
    log(copyCarried(main, worktree));
    // The checks know what is green on this content already and run the rest.
    const judged = await run([process.execPath, join(import.meta.dirname, "rebuild-checks.ts"), "--dir", worktree, "--verdicts", join(main, "local", "land", "verdicts.jsonl"),
      ...(o.recheck ? ["--recheck"] : [])], main, 30 * 60_000);
    if (!judged.ok) return refuse(`checks are red; see ${logFile}`);
    // A leak in a commit message needs a history rewrite: the branch's messages go through the private-name scan as well.
    if (commits.length && existsSync(join(worktree, "src", "Daoris.Doctrine"))) {
      if (!existsSync(join(worktree, doctrineDll)) && !(await run(["dotnet", "build", join("src", "Daoris.Doctrine"), ...buildOptions()], worktree, 300_000)).ok)
        return refuse(`the commit messages' name check did not build; see ${logFile}`);
      const messages = join(worktree, "local", "land-messages.txt");
      mkdirSync(join(worktree, "local"), { recursive: true });
      writeFileSync(messages, commits.map(({ body }) => body).join("\n"));
      if (!(await run(["dotnet", doctrineDll, "check", "names", "--message", messages], worktree)).ok) return refuse(`a commit message names something private; see ${logFile}`);
    }
    // Checks can move a branch without changing a file: both ends stand where they were judged, or nothing lands.
    if (expected && ![[await standing(main), home], [await standing(worktree), work]].every(([now, then]) => !now.dirty && now.branch === then.branch && now.head === then.head))
      return refuse("expected candidate, tree or destination changed during checks");
    if (o.dryRun) return { ok: true, message: "dry run: checks green, nothing landed" };

    if (expected) {
      // Compare the named line in Git's ref transaction. A rewind can still be an ancestor.
      if (!(await git(main, "update-ref", "--no-deref", "refs/heads/main", tip, home.head)).ok) return refuse(`main changed at the fast-forward; see ${logFile}`);
      // Refresh only the old checkout. A two-tree update refuses to overwrite intervening edits.
      const now = await standing(main);
      if (now.branch !== "main" || now.head !== tip || !(await git(main, "read-tree", "-u", "-m", home.head, tip)).ok)
        return refuse(`main moved but its checkout needs attention; see ${logFile}`);
    } else if (!(await git(main, "merge", "--ff-only", "--quiet", tip)).ok) return refuse(`main would not fast-forward; see ${logFile}`);
    if (o.push && !(await git(main, "push", "origin", "main")).ok) return refuse(`landed locally, push failed; see ${logFile}`);
    let rows = "(no census)";
    try { const c = census(main); rows = format(c.rows, c.total); } catch { /* a checkout without units.json */ }
    const range = commits.map(({ sha, subject }) => `${sha.slice(0, 10)} ${subject}`).join("\n");
    return { ok: true, message: `checks: ${judged.out.split(/\r?\n/).at(-1)}\nlanded:\n${range}\n${rows}` };
  }

  // What Delivery proved is what stands here. Commits do not change, so this is asked once, however long the checks run.
  async function matches(proof: Expected, head: string, candidate: string, worktree: string) {
    if (proof.line !== "main" || branch === "main" || proof.head !== head || proof.candidate !== candidate) return false;
    const trees = await git(worktree, "rev-parse", `${candidate}^{tree}`, `${head}^{tree}`);
    const [tree, base] = trees.out.split(/\r?\n/);
    return trees.ok && tree === proof.tree && base !== tree && (await git(main, "merge-base", "--is-ancestor", head, candidate)).ok &&
      (await git(main, "diff", "--no-renames", "--quiet", head, candidate, "--", ":(icase)daoris.json", ":(icase)daoris.lock")).ok;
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
  const r = await land(p.branch, { main: root || process.cwd(), expected: p.expected, dryRun: p.dryRun, push: p.push, recheck: p.recheck, waiveTestsFirst: p.waive, lockToken: process.env.DAORIS_LAND_LOCK });
  console.log(r.message);
  process.exit(r.ok ? 0 : 1);
}
