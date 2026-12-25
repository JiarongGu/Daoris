import { createContext, use, useCallback, useMemo, useRef, useState, type ReactNode } from "react";
import { Badge } from "../../foundation/status.tsx";
import { Button } from "../../foundation/button.tsx";
import type { LoadStatus } from "../core/types.ts";
import { Segments } from "../../foundation/segments.tsx";

/* 示例自己的小工具：假装有一个宿主，会花一点时间，也会按要求失败一次。 */
export type Stage = "ready" | "loading" | "error" | "empty";

interface Stand {
  stage: Stage;
  status: LoadStatus;
  /** 模拟一次宿主操作：等一会儿，记到事件条上；打开“下一次失败”时拒绝。 */
  act: (event: string, wait?: number) => Promise<void>;
  /** 只记事件，不等。 */
  say: (event: string) => void;
  retry: () => void;
}

const StandContext = createContext<Stand | null>(null);
export const useStand = (): Stand => use(StandContext)!;

const stages: { value: Stage; label: string }[] = [{ value: "ready", label: "有内容" }, { value: "empty", label: "空的" }, { value: "loading", label: "读取中" }, { value: "error", label: "读取失败" }];

export function DemoStand({ children }: { children: ReactNode }) {
  const [stage, setStage] = useState<Stage>("ready");
  const [failing, setFailing] = useState(false);
  const [events, setEvents] = useState<{ id: number; text: string }[]>([]);
  const next = useRef(0);
  const fail = useRef(false);
  fail.current = failing;
  const say = useCallback((text: string) => setEvents((old) => [{ id: next.current++, text }, ...old].slice(0, 4)), []);
  const act = useCallback(async (event: string, wait = 500) => {
    const broken = fail.current;
    setFailing(false);
    await new Promise((resolve) => setTimeout(resolve, wait));
    if (broken) { say(`${event} → 失败`); throw new Error("示例里故意让它失败的，内容还在，再按一次就好"); }
    say(event);
  }, [say]);
  const stand = useMemo<Stand>(() => ({ stage, status: stage === "loading" || stage === "error" ? stage : "ready", act, say, retry: () => setStage("ready") }), [stage, act, say]);
  return (
    <StandContext value={stand}>
      <div className="du-context-demo-bar">
        <Badge tone="info">本地示例</Badge>
        <span className="du-context-note">操作只在这个页面里生效，刷新即还原，不连接任何服务。</span>
        <span className="du-context-grow" />
        <Segments label="数据状态" value={stage} onChange={setStage} options={stages} />
        <Button size="sm" aria-pressed={failing} onClick={() => setFailing(!failing)}>让下一次操作失败</Button>
      </div>
      {children}
      <div className="du-context-demo-events" aria-label="最近的事件">
        <span className="du-context-label">事件</span>
        {events.length === 0 ? <span className="du-context-faint">点一点上面的内容，回调会记在这里</span> : events.map((event) => <code key={event.id}>{event.text}</code>)}
      </div>
    </StandContext>
  );
}

/** 一个组件一块，写清名字和看点。 */
export function Piece({ name, note, children, wide }: { name: string; note?: string; children: ReactNode; wide?: boolean }) {
  return (
    <section className="du-context-demo-piece" data-wide={wide || undefined}>
      <header><code>{name}</code>{note && <span>{note}</span>}</header>
      <div>{children}</div>
    </section>
  );
}
