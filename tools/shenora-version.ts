// The Shenora version is written once, in `src/Rebuild.props` (ShenoraVersion); the page's `@shenora/react` must name the same one.
import { readFileSync } from "node:fs";
import { join, resolve } from "node:path";

/** Why the two differ, else null. */
export function mismatch(root: string): string | null {
  const props = readFileSync(join(root, "src", "Rebuild.props"), "utf8").match(/<ShenoraVersion>([^<]+)<\/ShenoraVersion>/)?.[1]?.trim();
  const page = JSON.parse(readFileSync(join(root, "src", "Daoris.Page", "package.json"), "utf8")).dependencies?.["@shenora/react"];
  if (!props) return "src/Rebuild.props has no ShenoraVersion";
  return page === props ? null : `the page's @shenora/react is ${page}, ShenoraVersion in src/Rebuild.props is ${props}: they must be one`;
}

if (import.meta.main) {
  const said = mismatch(resolve(process.argv[2] ?? "."));
  if (said) console.error(said);
  process.exit(said ? 1 : 0);
}
