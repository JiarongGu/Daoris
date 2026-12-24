import { useRef, useState } from "react";
import type { RewriteVersion } from "../index.ts";
import { results } from "./data.ts";
import { useTimers } from "./kit.tsx";

/** 假的改写服务：一小段一小段地写出来，第三版故意失败一次，好看到重试。 */
export function useRewrite() {
  const after = useTimers();
  const [versions, setVersions] = useState<RewriteVersion[]>([]);
  const stopNow = useRef<() => void>(undefined);
  const turn = useRef(0);
  const change = (id: string, next: Partial<RewriteVersion>) => setVersions((old) => old.map((item) => (item.id === id ? { ...item, ...next } : item)));

  const stream = (id: string, text: string) => {
    let shown = 0;
    let cancel = () => {};
    const step = () => {
      shown += 3;
      change(id, { text: text.slice(0, shown), state: shown < text.length ? "running" : "done" });
      if (shown < text.length) cancel = after(step, 36);
    };
    cancel = after(step, 320);
    stopNow.current = () => { cancel(); change(id, { state: "stopped" }); };
  };
  const write = (paragraph: string, key: string, fresh: boolean) => {
    const at = fresh ? 0 : versions.length;
    const texts = results[paragraph]?.[key] ?? [];
    const id = `v${++turn.current}`;
    if (fresh) stopNow.current?.();
    const row: RewriteVersion = { id, text: "", state: "running", by: "示例模型" };
    setVersions((old) => (fresh ? [row] : [...old, row]));
    if (at === 2) after(() => change(id, { state: "failed", problem: "这会儿太忙，没有写成" }), 700);
    else stream(id, texts[at % texts.length] ?? "");
  };
  const retry = (id: string, paragraph: string, key: string) => { change(id, { state: "running", text: "" }); stream(id, results[paragraph]?.[key]?.[0] ?? ""); };
  return { versions, write, retry, stop: () => stopNow.current?.() };
}
