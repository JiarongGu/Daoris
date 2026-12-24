import { useEffect, useRef, useState } from "react";
import { TerminalBuffer } from "../core/terminal.ts";
import { CommandCard, type CommandRun, type CommandState } from "../terminal/CommandCard.tsx";
import { TerminalSession } from "../terminal/TerminalSession.tsx";
import { TerminalView } from "../terminal/TerminalView.tsx";
import { placeText } from "../parts/links.tsx";
import { buildLog, installSteps, lineSteps, testLog, testSteps, typeLog, type Step } from "./logs.ts";
import { later, Part, Stage, Toggle, useReport, useSize } from "./kit.tsx";

const scenes = [["session", "能敲命令"], ["readonly", "只能看"], ["empty", "刚打开"], ["cards", "对话里的卡片"]] as const;
type Scene = (typeof scenes)[number][0];

interface Script { steps: Step[]; code: number; purpose?: string }

/** 假的命令行：认得几条命令，其余的照实说找不到。 */
function scriptOf(command: string): Script {
  const text = command.trim();
  if (/^(pnpm|npm run|npm) (install|i)\b/.test(text)) return { steps: installSteps(), code: 0 };
  if (/\btest\b/.test(text)) return { steps: testSteps(), code: 1 };
  if (/\bbuild\b/.test(text)) return { steps: lineSteps(buildLog, 260), code: 0 };
  if (/\b(tsc|typecheck)\b/.test(text)) return { steps: [{ wait: 1200, text: "" }, ...lineSteps(typeLog, 20)], code: 2 };
  if (text === "pwd") return { steps: lineSteps("/work/shelf", 10), code: 0 };
  if (/^echo\b/.test(text)) return { steps: lineSteps(text.slice(5).replace(/^(["'])(.*)\1$/s, "$2"), 10), code: 0 };
  if (/^sleep\b/.test(text)) return { steps: [{ wait: Math.min(60, Number(text.slice(6)) || 3) * 1000, text: "" }], code: 0 };
  if (text === "ls") return { steps: lineSteps("\u001b[34mdocs\u001b[0m  \u001b[34mserver\u001b[0m  \u001b[34msrc\u001b[0m  README.md  package.json  settings.json", 10), code: 0 };
  if (/^git status/.test(text)) return { steps: lineSteps("On branch feature/keep-progress\nChanges not staged for commit:\n\t\u001b[31mmodified:   src/reader/progress.ts\u001b[0m\n\t\u001b[31mmodified:   src/reader/store.ts\u001b[0m", 10), code: 0 };
  return { steps: [{ wait: 60, text: `shell: ${text.split(/\s/)[0]}: command not found\n`, stream: "error" }], code: 127 };
}

const KNOWN = ["pnpm install", "pnpm test", "pnpm build", "pnpm typecheck", "git status", "ls", "pwd", "echo 你好", "sleep 5"];
let serial = 0;

function past(command: string, output: string, exitCode: number, took: number): CommandRun {
  const endedAt = Date.now() - 60_000;
  return { id: `past-${++serial}`, command, cwd: "/work/shelf", state: exitCode ? "failed" : "done", exitCode, output, startedAt: endedAt - took, endedAt };
}

function useShell(initial: () => CommandRun[]) {
  const [runs, setRuns] = useState<readonly CommandRun[]>(initial);
  const going = useRef(new Map<string, () => void>());
  const lines = useRef<Promise<void>>(Promise.resolve());
  useEffect(() => {
    const all = going.current;
    return () => { for (const stop of all.values()) stop(); };
  }, []);

  const set = (id: string, part: Partial<CommandRun>) => setRuns((before) => before.map((run) => run.id === id ? { ...run, ...part } : run));
  const run = (command: string) => {
    const id = `run-${++serial}`;
    const output = new TerminalBuffer();
    let stopped = false;
    let wake = () => {};
    setRuns((before) => [...before, { id, command, cwd: "/work/shelf", state: "queued", output }]);
    going.current.set(id, () => { stopped = true; wake(); });
    // 前一条没跑完就排着。
    lines.current = lines.current.then(async () => {
      if (stopped) { set(id, { state: "stopped" }); return; }
      const script = scriptOf(command);
      set(id, { state: "running", startedAt: Date.now() });
      for (const step of script.steps) {
        await new Promise<void>((resolve) => { const timer = window.setTimeout(resolve, step.wait); wake = () => { window.clearTimeout(timer); resolve(); }; });
        if (stopped) break;
        output.write(step.text, { stream: step.stream });
      }
      if (stopped) output.write("^C\n", { stream: "system" });
      output.flush();
      going.current.delete(id);
      set(id, { state: stopped ? "stopped" : script.code ? "failed" : "done", exitCode: stopped ? 130 : script.code, endedAt: Date.now() });
    });
  };
  const stop = async (target: CommandRun) => { await later(250); going.current.get(target.id)?.(); };
  const clear = () => setRuns((before) => before.filter((item) => item.state === "running" || item.state === "queued"));
  return { runs, run, stop, clear };
}

export function Commands() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<Scene>("session");
  const [locked, setLocked] = useState(false);
  const [whole, setWhole] = useState<CommandRun | null>(null);
  const shell = useShell(() => [past("git status", "On branch feature/keep-progress\nnothing to commit, working tree clean", 0, 90), past("pnpm test", testLog, 1, 3410)]);
  const fresh = useShell(() => []);
  const shared = {
    size: size === "large" ? "medium" as const : "small" as const, cwd: "/work/shelf",
    onOpenFile: (place: Parameters<typeof placeText>[0]) => report(`打开 ${placeText(place)}`),
    onExpand: (run: CommandRun) => { setWhole(run); report(`单独看 ${run.command} 的输出`); },
  };
  const complete = (text: string) => KNOWN.find((command) => command.startsWith(text) && command !== text);
  const session = (from: typeof shell) => (
    <TerminalSession
      key={scene} {...shared} title="书架" runs={from.runs} complete={complete} onRun={from.run} onStop={from.stop} onRerun={(run) => from.run(run.command)} onClear={from.clear}
      disabledReason={locked ? "成员正在用这个终端，等它做完再输入" : undefined}
    />
  );
  return (
    <Stage
      scenes={scenes} scene={scene} onScene={(next) => { setScene(next); setWhole(null); }} fill={scene !== "cards"}
      note={scene === "session" || scene === "empty" ? <>试试 {KNOWN.slice(0, 5).map((command) => <code key={command}>{command}</code>)}。右方向键接受补全，上下键翻历史，Ctrl+C 打断。</> : undefined}
      tools={scene === "session" && <Toggle on={locked} onChange={setLocked}>停用输入</Toggle>}
    >
      {scene === "cards" ? <Cards size={shared.size} onOpenFile={shared.onOpenFile} /> : (
        <div className="du-developer-demo-split" data-side={whole ? "" : undefined}>
          {scene === "session" ? session(shell) : scene === "empty" ? session(fresh) : <TerminalSession key={scene} {...shared} title="昨天的会话" runs={shell.runs} />}
          {whole && (
            <TerminalView
              key={whole.id} title={whole.command} size={shared.size} onOpenFile={shared.onOpenFile}
              {...(whole.output instanceof TerminalBuffer ? { buffer: whole.output } : { text: whole.output ?? "" })}
            />
          )}
        </div>
      )}
    </Stage>
  );
}

const states: { state: CommandState; command: string; purpose?: string; output?: string; exitCode?: number; took?: number }[] = [
  { state: "running", command: "pnpm test --watch", purpose: "改完之后再跑一遍测试", output: testLog.split("\n").slice(0, 5).join("\n"), took: 8200 },
  { state: "queued", command: "pnpm build", purpose: "确认能打包" },
  { state: "done", command: "pnpm typecheck", purpose: "检查类型", output: "没有错误", took: 2300 },
  { state: "failed", command: "pnpm typecheck", purpose: "检查类型", output: typeLog, exitCode: 2, took: 2900 },
  { state: "timeout", command: "curl -fsS https://sync.example.com/health", output: "* Connected to sync.example.com port 443", took: 30_000 },
  { state: "stopped", command: "pnpm serve", output: "listening on http://localhost:5180", took: 61_000 },
  { state: "refused", command: "rm -rf ~/Books", purpose: "清空书库" },
  { state: "done", command: "for name in src/*/; do\n  echo \"$name\"\n  wc -l \"$name\"*.ts | tail -1\ndone", purpose: "数一数每个目录多少行", output: "src/reader/\n  412 total\nsrc/shelf/\n  655 total", took: 140 },
];

function Cards({ size, onOpenFile }: { size: "small" | "medium"; onOpenFile: (place: Parameters<typeof placeText>[0]) => void }) {
  const report = useReport();
  const [now] = useState(() => Date.now());
  const [over, setOver] = useState<Readonly<Record<number, CommandState>>>({});
  return (
    <Part title="一条命令的各种下场" note="先说为什么跑，再给命令本身。没成的自己展开，成了的收着。">
      {states.map(({ took = 0, ...item }, index) => {
        const state = over[index] ?? item.state;
        const run: CommandRun = {
          ...item, id: String(index), state, cwd: "/work/shelf", startedAt: took ? now - took : undefined, endedAt: took && state !== "running" ? now : undefined,
        };
        return (
          <CommandCard
            key={index} run={run} size={size} fit={10} onOpenFile={onOpenFile}
            onStop={async () => { await later(500); setOver((before) => ({ ...before, [index]: "stopped" })); report("停下了命令"); }}
            onRerun={async () => { await later(500); report(`重跑 ${item.command.split("\n")[0]}`); }}
          />
        );
      })}
    </Part>
  );
}
