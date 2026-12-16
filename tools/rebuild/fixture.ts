import { mkdirSync, mkdtempSync, rmSync } from "node:fs";
import { join } from "node:path";
import { after } from "node:test";

// Register before setup can fail. The hook belongs to the current test, or the suite for a shared tree.
export function fixture(prefix: string) {
  const fixtures = join(import.meta.dirname, "..", "..", "_fixtures");
  mkdirSync(fixtures, { recursive: true });
  const dir = mkdtempSync(join(fixtures, prefix + "-"));
  after(() => rmSync(dir, { recursive: true, force: true, maxRetries: 3 }));
  return dir;
}
