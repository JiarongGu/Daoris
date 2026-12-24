// Build a local feed without building the product, tests or examples.
import { spawnSync } from "node:child_process";
import { unlinkSync } from "node:fs";
import { basename, join, resolve } from "node:path";
import { projectGraph, solutionFilter, solutionProjects } from "./rebuild-checks.ts";

export function packages(root: string, names: string[] = []) {
  const solution = solutionProjects(root);
  const graph = projectGraph(root, solution);
  const selected = names.map(name => {
    const project = solution.find(path => basename(path, ".csproj").toLowerCase() === name.toLowerCase());
    if (!project) throw new Error(`No project named ${name} in the solution`);
    return project;
  });
  const packs = (path: string) => graph.items(path).files.includes("src/Package.props");
  const feed = graph.dependencies(selected.length ? selected : solution.filter(packs));
  for (const path of feed)
    if (!solution.includes(path) || !packs(path)) throw new Error(`${path} has no package in this feed`);
  return feed;
}

if (import.meta.main) {
  const [version, folder = "_fixtures/packages", ...names] = process.argv.slice(2);
  if (!version) throw new Error("node tools/packages.ts <version> [output folder] [package names ...]");
  const root = resolve(import.meta.dirname, "..");
  const filter = solutionFilter(root, join(root, "_fixtures", `packages-${process.pid}.slnf`), packages(root, names));
  try {
    const result = spawnSync("dotnet", ["pack", filter, "-p:Version=" + version, "-o", resolve(folder)], { stdio: "inherit", windowsHide: true });
    if (result.error) throw result.error;
    process.exitCode = result.status ?? 1;
  } finally {
    unlinkSync(filter);
  }
}
