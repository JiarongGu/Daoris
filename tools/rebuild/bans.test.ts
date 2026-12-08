import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { test } from "node:test";

const root = join(import.meta.dirname, "..", "..");

// The bans as a planted project sees them (src/Banned.props, which the core's projects and Drivers import): every way of starting a process they name, and
// a native library loaded by hand, is a build error at its line, so a symbol file the analyzer no longer reads, which bans nothing and builds green, fails here.
test("a project under the bans that starts a process or loads a native library does not build, and each is an error at its line", () => {
  mkdirSync(join(root, "_fixtures"), { recursive: true });
  const dir = mkdtempSync(join(root, "_fixtures", "bans-"));
  try {
    writeFileSync(join(dir, "Planted.csproj"), `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <Import Project="${join(root, "src", "Banned.props")}" />
</Project>
`);
    writeFileSync(join(dir, "Planted.cs"), [
      "using System.Diagnostics;",
      "using System.Runtime.InteropServices;",
      "static class Planted",
      "{",
      "    static void Static() => Process.Start(new ProcessStartInfo(\"x\"));",
      "    static void Instance() => new Process { StartInfo = new ProcessStartInfo(\"x\") }.Start();",
      "    [DllImport(\"kernel32.dll\")] static extern bool CreateProcessW();",
      "    static IntPtr Loaded() => NativeLibrary.GetExport(NativeLibrary.Load(\"kernel32.dll\"), \"CreateProcessW\");",
      "}",
    ].join("\n"));
    const r = spawnSync("dotnet", ["build", dir, "-nologo"], { encoding: "utf8", timeout: 300_000 });
    const out = (r.stdout ?? "") + (r.stderr ?? "");
    assert.notEqual(r.status, 0, out);
    for (const line of [5, 6, 7, 8]) assert.match(out, new RegExp(`Planted\\.cs\\(${line},\\d+\\): error RS0030`), `line ${line} is not refused:\n${out}`);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
