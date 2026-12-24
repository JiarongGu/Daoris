// Makes `dist` the package others install: a manifest that names the built files, the README and the licence, beside a copy of the documents package it reads
// Markdown with. That copy is bundled, so one archive installs with no registry and no second one. This folder's own manifest links the source instead.
import { cpSync, existsSync, readFileSync, rmSync, writeFileSync } from "node:fs";

process.chdir(import.meta.dirname);
const documents = "../Packages/Daoris.Documents/dist", read = path => JSON.parse(readFileSync(path, "utf8"));
if (!existsSync(documents + "/package.json")) throw new Error("Build @daoris/documents first: npm run build --prefix src/Packages/Daoris.Documents");

const { name, version, license, description, type, sideEffects, peerDependencies } = read("package.json"), bundled = read(documents + "/package.json");
const entry = (path, types = `${path}/index.d.ts`) => ({ types, default: `${path}/index.js` });
writeFileSync("dist/package.json", JSON.stringify({ name, version, license, description, type, sideEffects,
  exports: { ".": entry("."), "./style.css": "./style.css", "./*": entry("./*") },
  dependencies: { [bundled.name]: bundled.version }, bundleDependencies: [bundled.name], peerDependencies }, null, 2) + "\n");
cpSync("README.md", "dist/README.md");
cpSync("../../LICENSE", "dist/LICENSE");
const place = "dist/node_modules/" + bundled.name;
rmSync(place, { recursive: true, force: true });
cpSync(documents, place, { recursive: true });
