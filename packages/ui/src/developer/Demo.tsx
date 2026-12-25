import { useCallback, useEffect, useRef, useState } from "react";
import { Button, ButtonGroup } from "../foundation/button.tsx";
import { useMedia, useRoving } from "../foundation/hooks.ts";
import { ThemeScope, ThemeSwitch, type ThemeMode } from "../foundation/theme.tsx";
import { Blocks } from "./demo/Blocks.tsx";
import { Commands } from "./demo/Commands.tsx";
import { Comparing } from "./demo/Comparing.tsx";
import { ReportContext, SizeContext } from "./demo/kit.tsx";
import { Merging } from "./demo/Merging.tsx";
import { Problems } from "./demo/Problems.tsx";
import { Reading } from "./demo/Reading.tsx";
import { Reviewing } from "./demo/Reviewing.tsx";
import { Terminals } from "./demo/Terminals.tsx";
import type { DeveloperSize } from "./index.ts";
import "./demo/demo.css";

const chapters = [
  ["review", "审阅变更", Reviewing], ["reading", "读代码", Reading], ["compare", "单份对照", Comparing], ["merge", "处理冲突", Merging],
  ["terminal", "终端输出", Terminals], ["commands", "命令", Commands], ["problems", "问题与调用栈", Problems], ["blocks", "行文里的代码", Blocks],
] as const;
const sizes: [DeveloperSize, string][] = [["small", "小"], ["medium", "中"], ["large", "大"]];

/** 代码、变更与终端的全部组件。代码、评论与命令都是编的，操作都是真的。 */
export default function Demo() {
  const [chapter, setChapter] = useState<(typeof chapters)[number][0]>("review");
  const [size, setSize] = useState<DeveloperSize>("medium");
  const systemDark = useMedia("(prefers-color-scheme: dark)");
  const outer = typeof document === "undefined" ? undefined : document.documentElement.dataset.theme;
  const [mode, setMode] = useState<ThemeMode>(outer === "dark" || outer === "light" ? outer : "system");
  const [event, setEvent] = useState("");
  const report = useCallback((text: string) => setEvent(text), []);
  const roam = useRoving({ selector: "[role='tab']", onMove: (element) => element.click() });
  const tabs = useRef<HTMLDivElement>(null);
  // 窄处章节排不下，选中的那一个要滚进来。
  useEffect(() => {
    const row = tabs.current;
    const tab = row?.querySelector<HTMLElement>("[aria-selected='true']");
    if (row && tab) row.scrollLeft = tab.offsetLeft - (row.clientWidth - tab.offsetWidth) / 2;
  }, [chapter]);
  const [, , Body] = chapters.find(([id]) => id === chapter)!;

  return (
    <ThemeScope theme={mode === "system" ? (systemDark ? "dark" : "light") : mode} className="du-developer-demo">
      <header className="du-developer-demo-top">
        <h1>代码、变更与终端</h1>
        <ButtonGroup label="代码字号" size="xs">{sizes.map(([id, name]) => <Button key={id} aria-pressed={size === id} onClick={() => setSize(id)}>{name}</Button>)}</ButtonGroup>
        <ThemeSwitch value={mode} onChange={setMode} />
      </header>
      <div ref={tabs} className="du-developer-demo-tabs" role="tablist" aria-label="章节" onKeyDown={roam}>
        {chapters.map(([id, name]) => (
          <Button
            key={id} id={`developer-tab-${id}`} role="tab" size="sm" variant={id === chapter ? "soft" : "ghost"} aria-selected={id === chapter}
            aria-controls="developer-chapter" tabIndex={id === chapter ? 0 : -1} onClick={() => { setChapter(id); setEvent(""); }}
          >{name}</Button>
        ))}
      </div>
      <main id="developer-chapter" role="tabpanel" aria-labelledby={`developer-tab-${chapter}`}>
        <SizeContext value={size}><ReportContext value={report}><Body /></ReportContext></SizeContext>
      </main>
      <footer className="du-developer-demo-event" role="status">{event ? <><b>刚才</b>{event}</> : <span>这里会写出组件刚刚报告的事件</span>}</footer>
    </ThemeScope>
  );
}
