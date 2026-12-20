// Measures the build output of this tree: bytes under every bin, obj and node_modules folder, a hard-linked file counted once
// (by device and inode), and the distinct contents among them (by hash). Prints a named file's count too:
//   node tools/bin-bytes.mjs [name-to-count, default e_sqlite3.dll]
import { createHash } from 'node:crypto';
import { lstatSync, readdirSync, readFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const name = process.argv[2] ?? 'e_sqlite3.dll';
const skip = new Set(['.git', 'local', '_fixtures']);
const kept = new Set(['bin', 'obj', 'node_modules']);

const files = [];
function walk(dir, inside) {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const path = join(dir, entry.name);
    if (entry.isSymbolicLink()) continue;
    if (entry.isDirectory()) {
      if (!inside && skip.has(entry.name)) continue;
      walk(path, inside || kept.has(entry.name));
    } else if (inside) {
      files.push(path);
    }
  }
}
walk(root, false);

let asFiles = 0;
let linked = 0;
let named = 0;
let distinct = 0;
const identities = new Set();
const contents = new Set();
const namedContents = new Set();
for (const path of files) {
  const stat = lstatSync(path, { bigint: true });
  asFiles += Number(stat.size);
  const identity = `${stat.dev}:${stat.ino}`;
  const first = !identities.has(identity);
  if (first) {
    identities.add(identity);
    linked += Number(stat.size);
  }
  const hash = createHash('sha1').update(readFileSync(path)).digest('hex');
  const key = `${stat.size}:${hash}`;
  if (!contents.has(key)) distinct += Number(stat.size);
  contents.add(key);
  if (path.endsWith(`\\${name}`) || path.endsWith(`/${name}`)) {
    named++;
    namedContents.add(hash);
  }
}
const mb = (n) => `${Math.round(n / 1048576)} MB`;
console.log(`files: ${files.length}`);
console.log(`bytes as files: ${mb(asFiles)}`);
console.log(`bytes, a linked file once: ${mb(linked)}`);
console.log(`bytes of distinct contents: ${mb(distinct)}`);
console.log(`${name}: ${named} files, ${namedContents.size} distinct contents`);
