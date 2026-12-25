import { useEffect, useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { TerminalBuffer } from "../core/terminal.ts";
import { TerminalView, type TerminalViewHandle } from "../terminal/TerminalView.tsx";
import { placeText } from "../parts/links.tsx";
import { fill, groupedLog, serverLine, testLog } from "./logs.ts";
import { later, Stage, Toggle, useReport, useSize } from "./kit.tsx";

const scenes = [
  ["live", "正在跑"], ["long", "六万行"], ["failed", "跑完，有错"], ["groups", "带分组"], ["earlier", "前面还有"],
  ["dropped", "太长，丢掉了开头"], ["waiting", "还没有输出"], ["silent", "跑完，没有输出"],
] as const;
type Scene = (typeof scenes)[number][0];

const notes: Record<Scene, string> = {
  live: "跟着最新一行走；往上滚就停下，底部告诉你又来了多少行。Ctrl+F 查找，漏斗按钮只看匹配的行。",
  long: "六万行一次写入，再长也只画看得见的。按 E 去下一处错误，右侧的短线是它们的位置。",
  failed: "文件位置能点，颜色跟着日夜走。",
  groups: "流水线日志里的分组可以收起。",
  earlier: "历史输出按需再取，眼前这一行不会跳走。",
  dropped: "只留最近两千行，行号照旧接着数。",
  waiting: "进程已经在，还没说话。",
  silent: "没有输出也是一种结果。",
};

export function Terminals() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<Scene>("live");
  const [times, setTimes] = useState(false);
  const [numbers, setNumbers] = useState(true);
  const view = useRef<TerminalViewHandle>(null);
  const shared = {
    size, lineNumbers: numbers, timestamps: times, onTimestampsChange: setTimes, ref: view,
    onOpenFile: (place: Parameters<typeof placeText>[0]) => report(`打开 ${placeText(place)}`),
    onExport: (text: string) => report(`导出 ${text.length} 个字符`),
  };
  const body = () => {
    switch (scene) {
      case "live": return <Live key={scene} shared={shared} />;
      case "long": return <Written key={scene} shared={shared} count={60000} title="pnpm serve" />;
      case "dropped": return <Written key={scene} shared={shared} count={9000} limit={2000} title="pnpm serve" />;
      case "earlier": return <Earlier key={scene} shared={shared} />;
      case "failed": return <TerminalView key={scene} {...shared} text={testLog} title="pnpm test" state="failed" />;
      case "groups": return <TerminalView key={scene} {...shared} text={groupedLog} title="检查" state="failed" />;
      case "waiting": return <TerminalView key={scene} {...shared} text="" title="pnpm serve" state="running" onStop={() => later(500).then(() => setScene("silent"))} />;
      case "silent": return <TerminalView key={scene} {...shared} text="" title="pnpm format" state="done" />;
    }
  };
  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene} note={notes[scene]}
      tools={<>
        <Toggle on={numbers} onChange={setNumbers}>行号</Toggle><Toggle on={times} onChange={setTimes}>时间</Toggle>
        <Button size="xs" variant="ghost" onClick={() => view.current?.find("失败")}>找“失败”</Button>
      </>}
    >
      {body()}
    </Stage>
  );
}

type Shared = Omit<Parameters<typeof TerminalView>[0], "buffer" | "text">;

function Live({ shared }: { shared: Shared }) {
  const [buffer] = useState(() => { const made = new TerminalBuffer(); fill(made, 0, 240); made.flush(); return made; });
  const [running, setRunning] = useState(true);
  const [fast, setFast] = useState(false);
  const at = useRef(240);
  useEffect(() => {
    if (!running) return;
    const timer = window.setInterval(() => {
      const count = fast ? 60 : 1 + (at.current % 3);
      fill(buffer, at.current, count);
      at.current += count;
    }, fast ? 50 : 420);
    return () => window.clearInterval(timer);
  }, [buffer, running, fast]);
  return (
    <TerminalView
      {...shared} buffer={buffer} title="pnpm serve" state={running ? "running" : "stopped"}
      onStop={async () => { await later(400); buffer.write("^C\n", { stream: "system" }); setRunning(false); }}
      extras={running
        ? <Button size="xs" variant="ghost" aria-pressed={fast} onClick={() => setFast(!fast)}>{fast ? "慢一点" : "快一点"}</Button>
        : <Button size="xs" variant="ghost" icon="play" onClick={() => setRunning(true)}>接着跑</Button>}
    />
  );
}

function Written({ shared, count, limit, title }: { shared: Shared; count: number; limit?: number; title: string }) {
  const [buffer] = useState(() => {
    const made = new TerminalBuffer({ limit: limit ?? 100_000 });
    fill(made, 0, count);
    made.flush();
    return made;
  });
  return <TerminalView {...shared} buffer={buffer} title={title} state="done" />;
}

function Earlier({ shared }: { shared: Shared }) {
  const total = 1200;
  const [from, setFrom] = useState(total - 200);
  const [busy, setBusy] = useState(false);
  const rows = useMemo(() => Array.from({ length: total - from }, (_, index) => serverLine(from + index)).join("\n"), [from]);
  return (
    <TerminalView
      {...shared} text={rows} title="昨天的运行" state="done"
      earlier={from > 0 ? { count: from, busy, onLoad: () => { setBusy(true); void later(600).then(() => { setFrom((before) => Math.max(0, before - 400)); setBusy(false); }); } } : undefined}
    />
  );
}
