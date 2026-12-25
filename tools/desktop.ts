// Ship exactly the files a fresh publish produced. Test the extracted copy, away from the build.
import { execFileSync, spawnSync } from "node:child_process";
import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { mismatch } from "./shenora-version.ts";

const root = resolve(import.meta.dirname, "..");
const [version, output = "publish"] = process.argv.slice(2);
if (!version || !/^[0-9][0-9A-Za-z.+-]*$/.test(version)) throw new Error("node tools/desktop.ts <version> [output folder]");
const oneVersion = (desktop?: string) => { const said = mismatch(root, { installed: true, desktop }); if (said) throw new Error(said); };
oneVersion();
const name = "Daoris-" + version + "-win-x64", file = name + ".zip";
const scratch = join(root, "_fixtures");
mkdirSync(scratch, { recursive: true });
const work = mkdtempSync(join(scratch, "desktop-"));
const stage = join(work, name), archive = join(work, file), unpack = join(work, "opened"), app = join(unpack, name);
const here = { cwd: root, windowsHide: true };
const tar = join(process.env.SystemRoot!, "System32", "tar.exe");
// Both answer with nothing for a clean checkout. A tree unpacked inside another one is not that one's commit, which is what git would name.
const stamp = [["rev-parse", "--show-prefix"], ["status", "--porcelain"]].map((ask) => spawnSync("git", ask, { ...here, encoding: "utf8" }))
  .every((said) => said.status === 0 && !said.stdout.trim());
if (!stamp) console.warn("Building a development archive without a commit stamp.");
try {
  execFileSync("dotnet", ["publish", "src/Daoris.Desktop", "-c", "Release", "-r", "win-x64", "--self-contained",
    "-p:Version=" + version, "-p:DaorisStamp=" + stamp, "-p:DaorisFullBin=true", "-p:DebugType=None", "-o", stage], { ...here, stdio: "inherit" });
  execFileSync(tar, ["-a", "-cf", archive, "-C", work, name], here);
  mkdirSync(unpack);
  execFileSync(tar, ["-xf", archive, "-C", unpack], here);
  oneVersion(app);
  const index = readFileSync(join(app, "page/index.html"), "utf8");
  const assets = [...index.matchAll(/(?:src|href)="\.\/([^"]+)"/g)].map(m => "page/" + m[1]);
  if (!assets.some(path => path.endsWith(".js"))) throw new Error("The page has no program");
  for (const path of ["Daoris.exe", "WebView2Loader.dll", "coreclr.dll", "LICENSE", "THIRD-PARTY-NOTICES.md", "Start.md",
    "desktop-notices.md", "notices/LibGit2Sharp.NativeBinaries/libgit2.license.txt",
    "notices/Microsoft.NETCore.App.Runtime.win-x64/THIRD-PARTY-NOTICES.TXT", ...assets])
    if (!existsSync(join(app, path))) throw new Error("Missing from the desktop: " + path);
  const home = join(work, "home");
  execFileSync(join(app, "daoris-host.exe"), ["serve", "--seat", "console"], {
    cwd: unpack, windowsHide: true, input: "status\nquit\n", timeout: 90000,
    env: { ...process.env, DAORIS_HOME: home },
  });
  if (!existsSync(join(home, "record.db"))) throw new Error("The published host did not open a new home");
  const destination = resolve(output);
  mkdirSync(destination, { recursive: true });
  const digest = createHash("sha256").update(readFileSync(archive)).digest("hex");
  const target = join(destination, file);
  copyFileSync(archive, target);
  writeFileSync(target + ".sha256", digest + "  " + file + "\n");
  console.log(target, digest);
} finally {
  rmSync(work, { recursive: true, force: true });
}
