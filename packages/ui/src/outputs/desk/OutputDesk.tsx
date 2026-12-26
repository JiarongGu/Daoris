/*
  产出面板。窄的时候清单和阅读区叠在一起，一次看一个；够宽就并排。
  看过的几项留在原处不拆，切走再切回来，滚到哪里、展开了什么都还在。
*/
import { useEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { SearchField } from "../../forms/index.ts";
import { IconButton } from "../../foundation/Button.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import { useWidth, useMergedRef } from "../../foundation/hooks.ts";
import { commandKey, isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu";
import { outputKey, outputOrder, type OutputStop } from "../core/gather.ts";
import { OutputList, useLeads } from "../list/List.tsx";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import { OutputReader } from "../reader/OutputReader.tsx";
import { Reading } from "../shelf/ShelfSplit.tsx";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/desk.css";

const KEPT = 5;

export interface OutputDeskProps extends RootProps {
  /** 只留最要紧的：没有来源、翻页和部件自己的工具栏。浮窗用它。 */
  tight?: boolean;
  /** 够这么宽就清单和阅读区并排。 */
  splitAt?: number;
  /** 右上角的按钮，例如关闭。 */
  end?: ReactNode;
  /** 接在“更多”里的，例如浮起、收起。 */
  arrange?: MenuEntryList;
  /** 一项都没有时显示什么。 */
  empty?: ReactNode;
  /** 在清单里按 Esc。 */
  onLeave?: () => void;
}

export function OutputDesk({ tight = false, splitAt = 780, end, arrange = [], empty, onLeave, className, style, ref }: OutputDeskProps) {
  const words = useWords();
  const { all } = useOutputParts();
  const { items, turns, view, current, latest, open, list, follow, hold, change } = useOutputs();
  const root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const width = useWidth(root);
  const split = !tight && width >= splitAt;
  const [searching, setSearching] = useState(false);
  const finding = searching || view.query !== "";

  const reading = current && outputKey(current);
  const [kept, setKept] = useState<readonly string[]>([]);
  if (reading && !kept.includes(reading)) setKept([...kept, reading].slice(-KEPT));
  const byKey = useMemo(() => new Map(all.map((item) => [outputKey(item), item] as const)), [all]);
  const leads = useLeads();
  const order = useMemo(() => outputOrder(items, turns, view, (rows) => { const { cards, rows: rest } = leads(rows); return [...cards, ...rest].map(({ one }) => one); }), [items, turns, view, leads]);
  // 翻的是正在看的这一样所在的那一串：交付归交付，过程归过程。
  const file = view.file ?? current?.changes?.[0]?.path, here = (stop: OutputStop) => stop.id === current?.id && (stop.file === undefined || stop.file === file);
  const run = order.find((stops) => stops.some(here)), at = run?.findIndex(here) ?? -1;
  const turn = (by: 1 | -1) => { const next = run?.[at + by]; if (next) open(next.id, next.file); };
  const more: MenuEntryList = [latest && { id: "follow", label: words.follow, icon: "eye", checked: view.following, onSelect: view.following ? hold : follow }, { type: "separator" }, ...arrange];

  // 叠着的时候，清单和阅读区换位，焦点跟着换；人不在面板里就不动它。
  const side = !split && reading ? "reader" : "list";
  const last = useRef({ side, id: current?.id });
  useEffect(() => {
    const was = last.current;
    last.current = { side, id: current?.id ?? was.id };
    if (split || was.side === side || !root.current) return;
    const at = document.activeElement;
    if (at !== document.body && !root.current.contains(at)) return;
    const target = side === "reader" ? root.current.querySelector<HTMLElement>("[data-outputs-pane]:not([inert]) > article") : root.current.querySelector<HTMLElement>(`[data-outputs-item="${CSS.escape(was.id ?? "")}"]`) ?? root.current.querySelector<HTMLElement>("[data-outputs-stop][tabindex='0']");
    target?.focus({ preventScroll: true });
  }, [side, split, current?.id]);

  const search = () => { if (reading && !split) list(); setSearching(true); };
  const stopSearch = () => { setSearching(false); change({ query: "" }); root.current?.querySelector<HTMLElement>("[data-outputs-stop][tabindex='0']")?.focus(); };
  const pressed = (event: KeyboardEvent) => {
    if (event.defaultPrevented || isComposing(event)) return;
    const step = event.altKey && !event.ctrlKey && !event.metaKey && (event.key === "ArrowUp" ? -1 : event.key === "ArrowDown" ? 1 : 0);
    if (step && current) turn(step);
    else if (commandKey(event) && !event.shiftKey && event.key.toLowerCase() === "f" && side === "list") search();
    else if (event.key === "Escape") { if (finding && side === "list") stopSearch(); else if (side === "reader" && !tight) list(); else if (onLeave) onLeave(); else return; }
    else return;
    event.preventDefault();
    event.stopPropagation();
  };

  return (
    <div style={style} ref={outer} className={cx("du-outputs-desk", className)} data-split={split || undefined} data-tight={tight || undefined} onKeyDown={pressed}>
      <div className="du-outputs-lists" data-finds={items.length > 0 || undefined} inert={side === "reader"} data-away={side === "reader" || undefined}>
        <header className="du-outputs-desk-head">
          <h2>{words.outputs}</h2>
          {items.length > 0 && <IconButton size="sm" icon="search" label={words.search} shortcut="mod+f" pressed={finding} onClick={() => { if (finding) stopSearch(); else search(); }} />}
          {more.some((entry) => entry && entry.type !== "separator") && <Menu label={words.arrange} align="end" entries={more} trigger={<IconButton size="sm" icon="more" label={words.arrange} />} />}
          {!split && end}
        </header>
        {finding && <div className="du-outputs-sift"><SearchField size="sm" value={view.query} onChange={(query) => change({ query })} placeholder={words.searchHint} aria-label={words.search} autoFocus /></div>}
        <div className="du-outputs-lists-room"><Reading value={reading === undefined ? undefined : split ? "beside" : "over"}><OutputList empty={empty} /></Reading></div>
      </div>
      <div className="du-outputs-panes" inert={side === "list" && !split} data-away={side === "list" && !split || undefined}>
        {kept.map((key) => {
          const active = key === reading, item = active ? current : byKey.get(key);
          return item && <div key={key} data-outputs-pane inert={!active} data-away={!active || undefined}>
            <OutputReader item={item} active={active} tight={tight} steps={active && run ? { at: at + 1, total: run.length, onStep: turn } : undefined} onBack={split ? undefined : () => list()} more={more} end={end} />
          </div>;
        })}
        {split && !reading && <div data-outputs-pane><header className="du-outputs-desk-head"><h2 />{end}</header><Empty art="folder" title={words.choose} /></div>}
      </div>
    </div>
  );
}
