// The Shenora version is declared once, in `src/Rebuild.props` (ShenoraVersion). The page's package and those a desktop resolved must be that one.
import { existsSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";

const react = "@shenora/react", json = (...path: string[]) => existsSync(join(...path)) ? JSON.parse(readFileSync(join(...path), "utf8")) : {};

/** Why a tree and what was made from it are not of one version, else null. The checks judge the tracked files alone. An archive is also judged by the
 *  page's `installed` package, which goes into the page and leaves no version there, and by the packages the unpacked `desktop` names as its own. */
export function mismatch(root: string, { installed = false, desktop }: { installed?: boolean; desktop?: string } = {}): string | null {
  const declared = readFileSync(join(root, "src", "Rebuild.props"), "utf8").match(/<ShenoraVersion>([^<]+)<\/ShenoraVersion>/)?.[1]?.trim();
  if (!declared) return "src/Rebuild.props has no ShenoraVersion";
  const page = join(root, "src", "Daoris.Page"), lock = json(page, "package-lock.json").packages ?? {};
  // package.json may name a file, whose version only the lock tells: the lock must be the one made for it.
  const asked = json(page, "package.json").dependencies?.[react], lockedFor = lock[""]?.dependencies?.[react];
  if (asked !== lockedFor) return `the page's package.json asks for ${react} ${asked}, its package-lock.json was made for ${lockedFor}: run npm install in src/Daoris.Page`;

  const found: [string, string | undefined][] = [["the page's locked " + react, lock["node_modules/" + react]?.version]];
  if (installed) found.push(["the page's installed " + react, json(page, "node_modules", react, "package.json").version]);
  if (desktop) {
    const packages = Object.keys(json(desktop, "Daoris.deps.json").libraries ?? {}).filter((name) => /^Shenora[./]/i.test(name)).map((name) => name.split("/"));
    found.push(...(packages.length ? packages : [["Shenora"]]).map(([name, version]): [string, string] => ["the desktop's " + name, version]));
  }
  const other = found.filter(([, version]) => version !== declared).map(([what, version]) => `${what} is ${version ?? "missing"}`);
  return other.length ? `src/Rebuild.props declares Shenora ${declared}, but ${other.join(", ")}: they must be one` : null;
}

if (import.meta.main) {
  const [root = ".", desktop] = process.argv.slice(2);
  const said = mismatch(resolve(root), { installed: !!desktop, desktop });
  if (said) console.error(said);
  process.exit(said ? 1 : 0);
}
