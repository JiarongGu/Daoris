// reads: Daoris.Rebuild.slnx src/*.props src/**/*.{csproj,props} tests/*.props tests/**/*.{csproj,props} examples/extensions/**/*.{csproj,props}
import assert from "node:assert/strict";
import { basename, join } from "node:path";
import { test } from "node:test";
import { describe, projectItems, selection, solutionProjects, type Options } from "../rebuild-checks.ts";
import { packages } from "../packages.ts";
import { fixture } from "./fixture.ts";

test("the installed drivers and external examples build from published contracts", () => {
  const root = join(import.meta.dirname, "..", "..");
  const feed = packages(root);
  const { references } = projectItems(root, "src/Daoris.Drivers/Daoris.Drivers.csproj");
  const installed = references.filter(p => /^Daoris\.(Driver|Plugins)\./.test(basename(p)));
  assert.ok(installed.length > 0);
  for (const path of installed) assert.ok(feed.includes(path), path);
  const examples = solutionProjects(root).filter(p => /^examples\/extensions\/[^/]+\/[^/]+\.csproj$/.test(p));
  assert.ok(examples.some(p => basename(p) === "Daoris.Example.Journal.csproj"));
  for (const example of examples) {
    const { references } = projectItems(root, example);
    assert.ok(references.length, example);
    for (const dependency of references) assert.ok(feed.includes(dependency), `${example} needs ${dependency} outside the feed`);
  }
  // A service can embed the kernel. A driver or a tool connection runs without one.
  const drivers = packages(root, installed.map(path => basename(path, ".csproj")));
  assert.ok(!drivers.some(p => basename(p) === "Daoris.Kernel.csproj"));
});

test("a local feed for selected packages includes shared imports once and leaves unrelated packages out", () => {
  const root = join(import.meta.dirname, "..", "..");
  const selected = packages(root, ["Daoris.Hal.Git", "daoris.hal.windows"]);
  assert.deepEqual(selected.map(p => basename(p, ".csproj")).sort(), ["Daoris.Hal", "Daoris.Hal.Git", "Daoris.Hal.Windows", "Daoris.Hal.Windows.Processes", "Daoris.Hal.Wsl"]);
  assert.throws(() => packages(root, ["Daoris.Hal.Git", "Daoris.Missing"]), /Daoris.Missing/);
  assert.throws(() => packages(root, ["Daoris.Drivers"]), /no package/);
});

const kernel = "src/Kernel/Kernel.csproj", views = "src/Views/Views.csproj", stub = "tests/Stub/Stub.csproj";
const inner = "tests/Kernel.Tests/Kernel.Tests.csproj", outer = "tests/Views.Tests/Views.Tests.csproj", window = "tests/Window.E2E.Tests/Window.E2E.Tests.csproj";
// A solution names a project as it likes, and a project another one: through a parent folder, in another case, or after its folder is gone.
const winding = "tests/X/../Winding.Tests/Winding.Tests.csproj", cased = "tests/Cased.Tests/Cased.Tests.csproj", orphan = "tests/Orphan.Tests/Orphan.Tests.csproj";
const one = "tools/rebuild/one.test.ts", two = "tools/rebuild/two.test.mjs";

// Linked sources, copied assets and two layers.
const items: Record<string, string> = {
  [kernel]: "",
  [inner]: '<ProjectReference Include="../../src/Kernel/Kernel.csproj" /><Import Project="../Wiring.props" />',
  [views]: '<ProjectReference Include="..\\Kernel\\Kernel.csproj" /><EmbeddedResource Include="../../words/*.json" /><!-- <None Include="../../words/raw/*.json" /> -->',
  [stub]: "",
  [outer]: '<ProjectReference Include="../../src/Views/Views.csproj" /><ProjectReference Include="../Stub/Stub.csproj" />' +
    '<Compile Include="../Kernel.Tests/Clock.cs" Link="Clock.cs" /><Content Include="../Schema/**/*.json" />',
  [window]: '<ProjectReference Include="../../src/Views/Views.csproj" />',
  [winding]: "",
  [cased]: '<ProjectReference Include="../../src/views/Views.csproj" />',
  [orphan]: '<ProjectReference Include="../../src/Gone/Gone.csproj" />',
};
const root = fixture("selection", {
  ...Object.fromEntries(Object.entries(items).map(([path, held]) => [path.replace("X/../", ""), `<Project><ItemGroup>${held}</ItemGroup></Project>`])),
  "Daoris.Rebuild.slnx": `<Solution>${Object.keys(items).map((path) => `<Project Path="${path}" />`).join("")}</Solution>`,
  "tests/Wiring.props": '<Project><ItemGroup><Compile Include="../../src/Host/Wiring.cs" /></ItemGroup></Project>',
  "src/Daoris.Page/window.test.ts": 'import { git } from "../../tools/rebuild/fixture.ts";',
  "tools/rebuild/fixture.ts": 'import { runTimed } from "../timed.mjs";',
  [one]: 'import { a } from "../a.ts";\nconst later = await import("../later.mjs");', "tools/a.ts": 'export { b } from "./b.ts";', "tools/b.ts": "",
  [two]: "// reads: src/*.props words/**/*.json\n",
});
const files = new Map(["Daoris.Rebuild.slnx", "src/Daoris.Page/tsconfig.json", "src/Daoris.Page/window.test.ts", one, two, "tools/rebuild/fixture.ts", "tools/a.ts"].map((path) => [path, ""]));
const same = (path: string) => process.platform === "win32" ? [path] : [];   // where a folder's case does not count

const picked = (steps: string[], changed: string[] | null, options: Options = {}) => {
  const chosen = selection(root, { files, changed }, options);
  return steps.flatMap((step) => chosen[step].filter((suite) => suite.run).map((suite) => suite.name));
};
const runs = (changed: string[] | null, options?: Options) => picked(["test", "page-tests", "kit-tests"], changed, options);
const normal = "tests/Winding.Tests/Winding.Tests.csproj";
const ordinary = [inner, outer, normal, cased, orphan];

test("changes travel out through references, never back in, and builds follow the same ways", () => {
  assert.deepEqual(runs(["src/Kernel/Bus.cs"]), [inner, outer, ...same(cased)]);
  assert.deepEqual(runs(["src/Views/Rows.cs"]), [outer, ...same(cased)]);
  assert.deepEqual(runs(["tests/Views.Tests/Read.cs"]), [outer]);
  assert.deepEqual(runs(["tests/Stub/Program.cs"]), [outer]);
  assert.deepEqual(picked(["build"], ["src/Views/Rows.cs"]), [views, outer, window, ...same(cased)]);
  assert.deepEqual(picked(["build"], ["docs/README.md"]), []);
});

test("linked files and resource patterns select their consumers, neighbours and comments do not", () => {
  assert.deepEqual(runs(["src/Host/Wiring.cs"]), [inner]);
  assert.deepEqual(runs(["src/Host/Other.cs"]), []);
  assert.deepEqual(runs(["tests/Kernel.Tests/Clock.cs"]), [inner, outer]);
  assert.deepEqual(runs(["tests/Kernel.Tests/Other.cs"]), [inner]);
  assert.deepEqual(runs(["tests/Schema/v1/run.json"]), [outer]);
  assert.deepEqual(runs(["tests/Schema/v1/run.txt"]), []);
  assert.deepEqual(runs(["words/en.json"]), [outer, ...same(cased), two]);
  assert.deepEqual(runs(["words/raw/en.json"]), [two]);
});

test("a parent folder in a name, another separator and a project that is gone are followed", () => {
  assert.deepEqual(runs(["tests/Winding.Tests/New.cs"]), [normal]);
  assert.deepEqual(runs(["tests\\X\\..\\Kernel.Tests\\Clock.cs"]), [inner, outer]);
  assert.deepEqual(runs(["src/Gone/Source.cs"]), [orphan]);
});

test("a node test follows what it imports, however far, and what it says it reads", () => {
  for (const path of [one, "tools/a.ts", "tools/b.ts", "tools/later.mjs"]) assert.deepEqual(runs([path]), [one], path);
  assert.deepEqual(runs(["words/deep/fr.json"]), [two]);
  assert.deepEqual(runs(["tools/units.json"]), []);
  assert.deepEqual(runs(["package.json"]), ["page-tests", one, two], "it says how node loads what stands under it");
  assert.deepEqual(runs(["src/Daoris.Page/src/gen/views.ts"]), ["page-tests"]);
  assert.deepEqual(runs(["src/Daoris.UI/src/conversation/prose.tsx"]), ["page-tests"]);
  assert.deepEqual(runs(["src/Daoris.UI/catalog/index.tsx"]), []);
  for (const path of ["tools/rebuild/fixture.ts", "tools/timed.mjs"]) assert.deepEqual(runs([path]), ["page-tests"], path);
});

test("a document reader belongs to its package, the page and the assembled desktop", () => {
  const documents = "src/Packages/Daoris.Documents/";
  const repository = join(import.meta.dirname, "..", "..");
  const listing = new Map([...files, [documents + "package.json", ""] as const]);
  const readers = (path: string) => Object.values(selection(repository, { files: listing, changed: [documents + path] }))
    .flat().filter(suite => suite.run).map(suite => suite.name).filter(name => name.endsWith("Daoris.Desktop.csproj") || name.endsWith("-tests"));
  assert.deepEqual(readers("src/paper.ts").sort(), ["documents-tests", "page-tests", "src/Daoris.Desktop/Daoris.Desktop.csproj"]);
  assert.deepEqual(readers("README.md"), []);
});

test("what every project reads without naming it selects them all, but no node test that does not say so", () => {
  for (const path of ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props", "global.json", "nuget.config", "src/BannedSymbols.txt", "src/xunit.runner.json",
    "src/.editorconfig", "tests/Shared.props", "tests/hang.runsettings", "tests/.runsettings", "Daoris.Rebuild.slnx"]) {
    assert.deepEqual(runs([path]), ordinary, path);
    assert.equal(picked(["build"], [path]).length, 9, path);
  }
  for (const path of ["src/Rebuild.props", "src/.hidden.props"]) assert.deepEqual(runs([path]), [...ordinary, ...(path.includes("hidden") ? [] : [two])], path);
});

test("the window requires an explicit request even for its own change, and an unknown change runs all else", () => {
  const all = [...ordinary, "page-tests", one, two];
  assert.deepEqual(runs(null), all);
  assert.deepEqual(runs([window]), []);
  assert.deepEqual(runs([], { e2e: true }), [window]);
  assert.deepEqual(runs(["tools/a.ts"], { e2e: true }), [window, one]);
  assert.deepEqual(runs([], { all: true }).sort(), [...all, window].sort());
});

test("a checkout without a solution or a page has only the checks of the whole tree", () => {
  const steps = Object.entries(selection(root, { files: new Map([["a.txt", ""]]), changed: [] })).filter(([, suites]) => suites.some((suite) => suite.run));
  assert.deepEqual(steps.map(([name]) => name), ["census", "references", "sleeps", "duplicates", "decisions"]);
});

test("the words name each suite that runs, and why the others need not", () => {
  const { test: suites } = selection(root, { files, changed: ["src/Host/Wiring.cs"] });
  assert.deepEqual(describe({ name: "test", suites }), ["run  test Kernel.Tests  src/Host/Wiring.cs changed",
    "skip test 4 suites  nothing it reads changed", "skip test Window.E2E.Tests  requires --e2e or --all"]);
});

// The real projects: a suite that starts real programs runs for the code that meets them and its own tests. Its build follows all it links.
test("the Windows suites run at their boundaries", () => {
  const four = ["Copies", "Land", "Map", "Plugins"], repository = join(import.meta.dirname, "..", "..");
  const of = (step: string, path: string, options = {}) => selection(repository, { files: new Map([["Daoris.Rebuild.slnx", ""]]), changed: [path] }, options)[step]
    .filter((suite) => suite.run).map((suite) => basename(suite.name, ".Windows.Tests.csproj").replace("Daoris.", "")).filter((name) => four.includes(name)).sort();
  const expected: [string, string[]][] = [
    ["src/Daoris.Copies/CheckoutFiles.cs", ["Copies"]], ["src/Daoris.Copies/Land/Rules.cs", ["Copies", "Land"]],
    ["src/Daoris.Map/CommitFiles.cs", ["Map"]], ["src/Packages/Daoris.Map.Analysis/Readers.cs", []], ["src/Daoris.Plugins/Run.cs", ["Plugins"]],
    ["src/Core/Daoris.Hal/Files.cs", four], ["src/Daoris.Hal.Protocol/Calls.cs", four], ["src/Daoris.Hal.Windows/Files.cs", four],
    ["src/Packages/Daoris.Hal.Windows.Processes/Breaker.cs", four],
    ["src/Packages/Daoris.Hal.Wsl/Mounts.cs", []], ["src/Packages/Daoris.Commands/CommandLine.cs", []],
    ["src/Packages/Daoris.Hal.Git/GitRepositories.cs", ["Copies", "Land", "Map"]],
    ["src/Packages/Daoris.Repositories/Checkout.cs", ["Copies", "Land", "Map"]],
    ["tests/Daoris.Testing/Scratch.cs", four], ["tests/Daoris.Testing/Other.cs", []],
    ["tests/Daoris.Copies.Windows.Tests/GitFixture.cs", ["Copies", "Land", "Map"]],
    ...four.map((name): [string, string[]] => [`tests/Daoris.${name}.Windows.Tests/Daoris.${name}.Windows.Tests.csproj`, [name]]),
    ...["src/Core/Daoris.Kernel/Bus.cs", "src/Daoris.Configuration/Plans.cs", "src/Daoris.Host/Wiring.cs", "src/Daoris.Delivery/Land.cs", "tools/land.ts", "Directory.Build.props"].map((path): [string, string[]] => [path, []]),
  ];
  for (const [path, suites] of expected) assert.deepEqual(of("test", path), suites, path);
  assert.deepEqual([of("build", "src/Core/Daoris.Kernel/Bus.cs"), of("build", "Directory.Build.props")], [four, four]);
  assert.deepEqual(of("test", "docs/README.md", { all: true }), four);
});
