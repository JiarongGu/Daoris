// Looks for private names before anything is published: in every file git tracks or would add, in what is staged, and in the commits not pushed yet.
// The names stand in local/sensitive-patterns.txt, one regular expression a line, a file git never carries. Without it this fails, since it could not look.
//   node tools/names.ts
import { execFileSync } from "node:child_process";
import { existsSync, readFileSync, statSync } from "node:fs";
import { join } from "node:path";
import { LIST } from "./worktree-setup.mjs";

export { LIST };

// A leak in any repository, whatever the list says.
const shapes: [string, RegExp][] = [
  ["a home folder on Windows", /[A-Z]:(?:\\{1,2}|\/)Users(?:\\{1,2}|\/)[\w.-]+/i],
  ["a home folder", /\/(?:home|Users)\/[a-z][\w.-]+/i],
  ["a GitHub token", /\b(?:gh[opsu]_\w{20,}|github_pat_\w{20,})/],
  ["a GitLab token", /\bglpat-[\w-]{20,}/],
  ["an API key", /\bsk-(?:[A-Za-z0-9]{20,}|(?:proj|ant)-[\w-]{20,})/],
  ["an AWS key", /\bAKIA[0-9A-Z]{16}\b/],
  ["a private key", /-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----/],
];

// None for a binary file, as git judges one.
function textOf(bytes: Buffer) {
  const wide = bytes[0] === 0xff && bytes[1] === 0xfe ? "utf-16le" : bytes[0] === 0xfe && bytes[1] === 0xff ? "utf-16be" : undefined;
  return !wide && bytes.subarray(0, 8000).includes(0) ? "" : new TextDecoder(wide).decode(bytes);
}

export function look(root: string) {
  const git = (...args: string[]) => execFileSync("git", args, { cwd: root, maxBuffer: 2 ** 30, windowsHide: true });
  const names = (...args: string[]) => [...new Set(git(...args, "-z").toString().split("\0").filter(Boolean))];
  const listed = existsSync(join(root, LIST));
  const terms = listed ? readFileSync(join(root, LIST), "utf8").split("\n").map(line => line.trim()).filter(line => line && !line.startsWith("#")) : [];
  const patterns = [...shapes, ...terms.map((term): [string, RegExp] => ["a private name", new RegExp(term, "i")])];
  const found: string[] = [];
  const read = (where: string, text: string, lines = false) => {
    for (const [what, pattern] of patterns) {
      const at = text.search(pattern);
      if (at >= 0) found.push(`${where}${lines ? `:${text.slice(0, at).split("\n").length}` : ""}: ${what}`);
    }
  };
  const files = names("ls-files", "--cached", "--others", "--exclude-standard");
  for (const file of files) {
    read(`${file} (path)`, file);
    if (statSync(join(root, file), { throwIfNoEntry: false })?.isFile()) read(file, textOf(readFileSync(join(root, file))), true);
  }
  for (const file of names("diff", "--name-only", "--ignore-submodules")) read(`${file} (staged)`, textOf(git("show", `:${file}`)));
  // A later commit can take a name out again, and the earlier one still publishes it. What a commit removes was public before.
  const log = (...args: string[]) => git("log", ...args, "HEAD", "--not", "--remotes").toString().split("\0").slice(1);
  const messages = log("--format=%x00%h%n%B"), commit = (text: string) => `commit ${text.split("\n", 1)[0]}`;
  for (const message of messages) read(`${commit(message)} (message)`, message);
  for (const patch of log("-p", "-U0", "--no-renames", "--format=%x00%h")) read(commit(patch), patch.split("\n").filter(line => !line.startsWith("-")).join("\n"));
  return { listed, found, looked: `${patterns.length} patterns, ${files.length} files, ${messages.length} commits not pushed` };
}

if (import.meta.main) {
  const { listed, found, looked } = look(process.cwd());
  for (const line of found) console.error(line);
  if (!listed) console.error(`${LIST} is not here, so no private name was looked for and this does not pass. A worktree gets it from tools/worktree-setup.mjs.`);
  if (listed && !found.length) console.log(`names: nothing found (${looked})`);
  process.exitCode = listed && !found.length ? 0 : 1;
}
