import { useCallback, useEffect, useRef, useState } from "react";
import { Button } from "../foundation/button.tsx";
import { useRoving } from "../foundation/hooks.ts";
import { Charts } from "./demo/Charts.tsx";
import { Drills, States, Timelines } from "./demo/More.tsx";
import { Overview } from "./demo/Overview.tsx";
import { Report } from "./demo/parts.tsx";
import { Tables } from "./demo/Tables.tsx";
import "./demo/demo.css";

const chapters = [["overview", "总览", Overview], ["tables", "表格与筛选", Tables], ["charts", "图表", Charts], ["timelines", "时间线", Timelines], ["drills", "钻取与详情", Drills], ["states", "状态", States]] as const;

/** 数据展示的全部组件，用同一份会话记录串起来。每章独立，切走就卸下。 */
export default function Demo() {
  const [chapter, setChapter] = useState<(typeof chapters)[number][0]>("overview");
  const [event, setEvent] = useState<{ name: string; detail?: string | undefined } | null>(null);
  const report = useCallback((name: string, detail?: string) => setEvent({ name, detail }), []);
  const roam = useRoving({ selector: "[role='tab']", onMove: (element) => element.click() });
  const tabs = useRef<HTMLDivElement>(null);
  // 窄处章节排不下，选中的那一个要滚进来。
  useEffect(() => { const row = tabs.current, tab = row?.querySelector<HTMLElement>("[aria-selected='true']"); if (row && tab) row.scrollLeft = tab.offsetLeft - (row.clientWidth - tab.offsetWidth) / 2; }, [chapter]);
  const [, , Body] = chapters.find(([key]) => key === chapter)!;
  return <Report value={report}><div className="du-data-demo">
    <header><h1>表格与图表</h1><p>看数、找数、往里钻。所有数字都是编的，所有操作都是真的。</p></header>
    <div ref={tabs} className="du-data-demo-tabs" role="tablist" aria-label="章节" onKeyDown={roam}>{chapters.map(([key, name]) => <Button key={key} id={`data-tab-${key}`} role="tab" size="sm" variant={key === chapter ? "soft" : "ghost"} aria-selected={key === chapter} aria-controls="data-chapter" tabIndex={key === chapter ? 0 : -1} onClick={() => { setChapter(key); setEvent(null); }}>{name}</Button>)}</div>
    <main id="data-chapter" role="tabpanel" aria-labelledby={`data-tab-${chapter}`}><Body /></main>
    {event && <div className="du-data-demo-event" role="status"><b>{event.name}</b>{event.detail && ` · ${event.detail}`}</div>}
  </div></Report>;
}
