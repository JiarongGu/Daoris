// The browser the stories are tested in, and its scratch, kept off the system drive without anyone setting a variable. One copy in the main
// checkout's _fixtures serves every worktree. vitest.config.ts imports this before Playwright, which reads where its browsers are as it loads.
//   node browser.ts : puts it there. Once is enough until Playwright itself changes.
import { spawnSync } from "node:child_process";
import { existsSync, mkdirSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { dirname, join, resolve } from "node:path";

const root = resolve(import.meta.dirname, "../.."), git = spawnSync("git", ["rev-parse", "--path-format=absolute", "--git-common-dir"], { cwd: root, encoding: "utf8", windowsHide: true });
const place = process.env.PLAYWRIGHT_BROWSERS_PATH ??= join(git.status === 0 ? dirname(git.stdout.trim()) : root, "_fixtures", "browsers");
const scratch = join(root, "_fixtures", "tmp");
mkdirSync(scratch, { recursive: true });
Object.assign(process.env, { TEMP: scratch, TMP: scratch, TMPDIR: scratch });

const playwright = createRequire(import.meta.url).resolve("playwright/package.json"), core = createRequire(playwright).resolve("playwright-core/package.json");

/** Before the first story: tells in one sentence what to do when the browser is not there. */
export default function ready(): void {
  const { browsers }: { browsers: { name: string; revision: string }[] } = JSON.parse(readFileSync(join(dirname(core), "browsers.json"), "utf8"));
  const { revision } = browsers.find(({ name }) => name === "chromium-headless-shell")!;
  if (!existsSync(join(place, `chromium_headless_shell-${revision}`, "INSTALLATION_COMPLETE")))
    throw new Error(`the browser for the story tests is not installed: run \`npm run browser -w @daoris/ui\` once, it goes to ${place} for every worktree`);
}

if (import.meta.main) process.exitCode = spawnSync(process.execPath, [join(dirname(playwright), "cli.js"), "install", "--only-shell", "chromium"], { stdio: "inherit", windowsHide: true }).status ?? 1;
