// Writes the package as others install it into `dist`: the sources as JavaScript with their types, beside a manifest that names them, the README and the licence.
// This folder's own manifest names the source, so the desktop page needs no build of it.
import { copyFileSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import ts from "typescript";

process.chdir(import.meta.dirname);
rmSync("dist", { recursive: true, force: true });

// Only what the entry reaches is built, and only with what a browser and Node share: a source that leans on either alone does not compile.
const { options, errors } = ts.getParsedCommandLineOfConfigFile("tsconfig.json", { noEmit: false, declaration: true, rootDir: "src", outDir: "dist", types: [] },
  { ...ts.sys, onUnRecoverableConfigFileDiagnostic: fault => { throw new Error(ts.flattenDiagnosticMessageText(fault.messageText, "\n")); } })!;
const program = ts.createProgram(["src/index.ts"], options), faults = [...errors, ...ts.getPreEmitDiagnostics(program)];
if (!faults.length) faults.push(...program.emit().diagnostics);
if (faults.length) {
  console.error(ts.formatDiagnostics(faults, { getCurrentDirectory: ts.sys.getCurrentDirectory, getCanonicalFileName: name => name, getNewLine: () => "\n" }));
  process.exit(1);
}

const { name, version, license, description, type, sideEffects, engines } = JSON.parse(readFileSync("package.json", "utf8"));
writeFileSync("dist/package.json", JSON.stringify({ name, version, license, description, type, sideEffects, engines,
  exports: { ".": { types: "./index.d.ts", default: "./index.js" } } }, null, 2) + "\n");
copyFileSync("README.md", "dist/README.md");
copyFileSync("../../../LICENSE", "dist/LICENSE");
