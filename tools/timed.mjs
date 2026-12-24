// A command with a deadline whose whole process tree ends at it: a spawn's own timeout kills only the direct child, so the hosts `dotnet test` starts outlive it.
import { spawn, spawnSync } from "node:child_process";

export function killTree(pid) {
  if (process.platform === "win32") spawnSync("taskkill", ["/T", "/F", "/PID", String(pid)], { stdio: "ignore", windowsHide: true });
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

/** Runs a command to its end and answers its status and all it said. At `timeout` ms the tree is killed and the status is 124; one that cannot start is 127. */
export function runTimed(cmd, args, { timeout, ...options }) {
  return new Promise((done) => {
    const said = { stdout: "", stderr: "" };
    const child = spawn(cmd, args, { stdio: ["ignore", "pipe", "pipe"], windowsHide: true, detached: process.platform !== "win32", ...options });
    let timer = setTimeout(() => { killTree(child.pid); end(124, `timed out after ${timeout} ms\n`); }, timeout);
    function end(status, why = "") {
      clearTimeout(timer);
      child.stdout.destroy();
      child.stderr.destroy();
      done({ status, stdout: said.stdout, stderr: said.stderr + why });
    }
    for (const stream of ["stdout", "stderr"]) child[stream].setEncoding("utf8").on("data", (text) => { said[stream] += text; });
    child.on("error", (e) => end(127, `${e.message}\n`));
    // Its output closes with it, unless a server it left behind holds the pipe: what was said by then is the answer.
    child.on("exit", (code) => { clearTimeout(timer); timer = setTimeout(end, 5_000, code ?? 1); });
    child.on("close", (code) => end(code ?? 1));
  });
}
