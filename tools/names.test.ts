import assert from "node:assert/strict";
import { rmSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";
import { commit, git, repository, write } from "./fixture.mjs";
import { LIST, look } from "./names.ts";

const list = "# a comment\nquillfeather\n";
const start = () => {
  const { repo } = repository({ ".gitignore": "local/\n", "a.txt": "plain\n" });
  write(repo, { [LIST]: list });
  return repo;
};

test("a private name is found in a file, in a path, in what is staged alone, and in a file git has not been given yet", () => {
  const repo = start();
  assert.deepEqual(look(repo).found, []);
  commit(repo, "two", { "b.txt": "one\ntwo Quillfeather\n", "quillfeather.txt": "" });
  write(repo, { "staged.txt": "quillfeather" });
  git(repo, "add", "-A");
  write(repo, { "staged.txt": "taken out again", "new.txt": "quillfeather" });
  const found = look(repo).found.join("\n");
  for (const place of ["b.txt:2:", "quillfeather.txt (path):", "staged.txt (staged):", "new.txt:1:"]) assert.ok(found.includes(place), `${place} in\n${found}`);
  assert.ok(!/two quillfeather/i.test(found), "a report never prints what it caught");
});

test("a commit not pushed yet is read too: its message, and what a later commit took out again", () => {
  const repo = start();
  commit(repo, "for quillfeather");
  commit(repo, "in", { "a.txt": "quillfeather\n" });
  commit(repo, "out", { "a.txt": "plain\n" });
  assert.equal(look(repo).found.filter((line: string) => line.startsWith("commit ")).length, 2);
  git(repo, "update-ref", "refs/remotes/origin/main", "HEAD");
  assert.deepEqual(look(repo).found, []);
});

test("a commit's message is read whole, the points of its lists too", () => {
  const repo = start();
  commit(repo, "tidy\n\n- take quillfeather out");
  assert.equal(look(repo).found.length, 1);
});

test("an API key is found whatever its maker writes after the first letters", () => {
  const repo = start(), body = "Ab1_".repeat(8);
  write(repo, { "one.txt": ["sk", "proj", body].join("-"), "two.txt": ["sk", "ant", "api03", body].join("-") });
  assert.deepEqual(look(repo).found.map((line: string) => line.split(":")[0]), ["one.txt", "two.txt"]);
});

test("without the list, what looks like a home folder or a key is still found, and the list is said to be missing", () => {
  const repo = start();
  rmSync(join(repo, LIST));
  write(repo, { "c.txt": ["", "home", "someone"].join("/") });
  const { listed, found } = look(repo);
  assert.equal(listed, false);
  assert.equal(found.length, 1);
});
