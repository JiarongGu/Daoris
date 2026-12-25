import { useCallback, useEffect, useRef, useState } from "react";
import { Button } from "../foundation/button.tsx";
import { useRoving } from "../foundation/hooks.ts";
import { Compare } from "./demo/compare.tsx";
import { Edges } from "./demo/edges.tsx";
import { Report } from "./demo/kit.tsx";
import { Pages } from "./demo/pages.tsx";
import { Pieces } from "./demo/pieces.tsx";
import { Reading } from "./demo/reading.tsx";
import { Review } from "./demo/review.tsx";
import { Writing } from "./demo/writing.tsx";
import "./demo/demo.css";

const chapters = [
  ["reading", "阅读与批注", Reading],
  ["review", "校阅", Review],
  ["compare", "版本对比", Compare],
  ["pages", "翻页与缩放", Pages],
  ["writing", "Markdown", Writing],
  ["pieces", "零件", Pieces],
  ["edges", "状态与边界", Edges],
] as const;

/** 文档目录的全部能力，用同一篇店务文稿串起来。每章独立，切走就卸下。 */
export default function Demo() {
  const [chapter, setChapter] = useState<(typeof chapters)[number][0]>("reading");
  const [said, setSaid] = useState<{ text: string; at: number }>();
  const report = useCallback((text: string) => setSaid({ text, at: Date.now() }), []);
  const roam = useRoving({ selector: "[role='tab']", onMove: (element) => element.click() });
  const tabs = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!said) return;
    const timer = setTimeout(() => setSaid(undefined), 2600);
    return () => clearTimeout(timer);
  }, [said]);
  // 窄处一排放不下，选中的那一个要滚进来
  useEffect(() => {
    const row = tabs.current;
    const tab = row?.querySelector<HTMLElement>("[aria-selected='true']");
    if (row && tab) row.scrollLeft = tab.offsetLeft - (row.clientWidth - tab.offsetWidth) / 2;
  }, [chapter]);
  const Body = (chapters.find(([id]) => id === chapter) ?? chapters[0])[2];
  return (
    <Report value={report}>
      <div className="du-documents-demo">
        <div ref={tabs} className="du-documents-demo-tabs" role="tablist" aria-label="示例" onKeyDown={roam}>
          {chapters.map(([id, name]) => (
            <Button key={id} id={`documents-tab-${id}`} role="tab" size="sm" variant={id === chapter ? "soft" : "ghost"} aria-selected={id === chapter} aria-controls="documents-chapter" tabIndex={id === chapter ? 0 : -1} onClick={() => setChapter(id)}>{name}</Button>
          ))}
        </div>
        <div id="documents-chapter" role="tabpanel" aria-labelledby={`documents-tab-${chapter}`} className="du-documents-demo-body"><Body /></div>
        <p className="du-documents-demo-said" role="status" data-shown={said ? "" : undefined}>{said?.text}</p>
      </div>
    </Report>
  );
}
