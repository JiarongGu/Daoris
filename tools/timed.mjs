// A command with a deadline whose whole process tree ends at it: `spawnSync`'s own timeout kills only the direct child, so the hosts `dotnet test` starts outlive it.
import { spawn, spawnSync } from "node:child_process";
import { fileURLToPath } from "node:url";

export function killTree(pid) {
  if (process.platform === "win32") spawnSync("taskkill", ["/T", "/F", "/PID", String(pid)], { stdio: "ignore" });
  else try { process.kill(-pid, "SIGKILL"); } catch { /* it ended already */ }
}

/** Ends, each with its tree, the processes whose command line holds this text, as a folder unique to one run marks that run's own. */
export function killHolding(text) {
  const listed = process.platform === "win32"
    ? spawnSync("powershell", ["-NoProfile", "-NonInteractive", "-Command",
      "[Console]::OutputEncoding = [Text.Encoding]::UTF8; Get-CimInstance Win32_Process | ForEach-Object { \"$($_.ProcessId) $($_.CommandLine)\" }"],
      { encoding: "utf8", maxBuffer: 64 << 20, windowsHide: true })
    : spawnSync("ps", ["-eo", "pid=,args="], { encoding: "utf8", maxBuffer: 64 << 20 });
  for (const line of (listed.stdout ?? "").split(/\r?\n/)) {
    const [, pid, command] = line.match(/^\s*(\d+) (.*)$/) ?? [];
    if (pid && Number(pid) !== process.pid && command.includes(text)) killTree(Number(pid));
  }
}

/** `spawnSync` of the command, run by this file as its own runner; at `timeout` ms the tree is killed and the status is 124. */
export function spawnTimed(cmd, args, { timeout, ...rest }) {
  return spawnSync(process.execPath, [fileURLToPath(import.meta.url), String(timeout), cmd, ...args], rest);
}

if (import.meta.main) {
  const [ms, cmd, ...args] = process.argv.slice(2);
  const child = spawn(cmd, args, { stdio: "inherit", detached: process.platform !== "win32" });
  const timer = setTimeout(() => { killTree(child.pid); console.error(`timed out after ${ms} ms`); process.exit(124); }, Number(ms));
  child.on("error", (e) => { console.error(e.message); process.exit(127); });
  child.on("exit", (code) => { clearTimeout(timer); process.exit(code ?? 1); });
}
