/*
  把手上的东西分组列出来：一样一行，名字在前，说明让位给名字，右边是改了几行和时间，指到才出现能做的事。窄的时候，从哪里来、说了什么在名字下面另占一行。
  同名的几件各露一截文件夹；跟着一件来的几件和它算一家，一起数、一起收；指针停在清单上时行不换位置；放在 ShelfSplit 里时，展开、找的词和滚到哪里都记着。
  有得看的几件排在最前，两列，露出自己的开头；旁边开着阅读区时，它们也收成一行。
  不需要 OutputsProvider，也不认识会话。每一行说什么、按下去做什么都由使用者给。
*/
import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import { useMergedRef } from "../../foundation/hooks.ts";
import { use, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { SearchField } from "../../forms/index.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { Skeleton } from "../../foundation/Loading.tsx";
import { VisuallyHidden } from "../../foundation/Text.tsx";
import { commandKey, cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import { textFinder } from "../core/gather.ts";
import { useStops } from "../list/stops.ts";
import { Heading } from "../parts/Heading.tsx";
import { useWords } from "../words.ts";
import { ShelfActs, ShelfTold, useShelfActs, type ShelfActList } from "./Acts.tsx";
import { createShelfMemory, Remembered, useRemembered } from "./memory.ts";
import { inPlace, openApart, tellApart } from "./names.ts";
import { leadingPeeks } from "./PeekView.tsx";
import { apartIn, Families, families, Row, type ShelfItem } from "./Rows.tsx";
import "../styles/parts.css";
import "../styles/desk.css";
import "../styles/shelf.css";

export interface ShelfGroup {
  id: string;
  /** 不给就没有标题，也不能收起。 */
  title?: string;
  items: readonly ShelfItem[];
  /** 先列几行，其余在原处展开。默认 6。卡片不算在内，跟着一件来的也不算，它们各自先列 3 行。 */
  most?: number;
  /** 最多几张卡片。默认 4，再多的照样一行，不会替它们去读内容。 */
  peeks?: number;
  /** 一开始收着。 */
  folded?: boolean;
  /** 整组一共改了几行，写在标题里。 */
  stat?: { added: number; removed: number } | undefined;
  /** 标题右边直接能按的。 */
  actions?: ShelfActList;
  /** 组里最后的一句，例如还有什么没能列出来。 */
  note?: string | undefined;
}

export interface ShelfProps extends RootProps {
  /** 整张清单的名字。 */
  label: string;
  groups: readonly ShelfGroup[];
  /** 正开着哪一样。 */
  current?: string | undefined;
  /** 一共有这么多行时给一个找名字的框。默认 14。 */
  findAt?: number;
  /** 一行都没有时说什么。 */
  empty?: ReactNode;
  /** 清单还没取到。照上次的行数先占住位置，很快就到的不闪一下。 */
  waiting?: boolean;
  /** 清单后面还有没取来的。 */
  more?: { label: string; onMore: () => void } | false | undefined;
}

function Group({ group, apart, opens, current, last, open, turn, extent }: {
  group: ShelfGroup; apart: ReadonlyMap<string, string>; opens: ReadonlyMap<string, string>; current: string | undefined; last: string | undefined; open: boolean; turn: () => void;
  extent: (key: string) => { shown: number | undefined; onShown: (shown: number) => void };
}) {
  const { title, items, most = 6, peeks, stat, actions, note } = group, { cards, rows } = leadingPeeks(items, peeks);
  const acting = useShelfActs(), line = (item: ShelfItem, lead?: boolean) => <Row key={item.id} item={item} apart={apart.get(item.id)} opens={opens.get(item.id)} current={item.id === current} last={current === undefined && item.id === last} lead={lead ?? false} />;
  return (
    <section className="du-outputs-section" aria-label={title}>
      {title !== undefined && <div className="du-outputs-shelf-head">
        <Heading title={title} count={families(items).length} open={open} onTurn={turn}>{stat && stat.added + stat.removed > 0 && <ChangeCount added={stat.added} removed={stat.removed} />}</Heading>
        {actions && <ShelfActs actions={actions} acting={acting} />}
      </div>}
      <ShelfTold acting={acting} />
      {open && cards.length > 0 && <ul className="du-outputs-cards">{cards.map((item) => line(item, true))}</ul>}
      {open && rows.length > 0 && <Families items={rows} most={most} keep={({ id }) => id === last} extent={(key) => extent(key ? `${group.id}\n${key}` : group.id)}>{(item) => line(item)}</Families>}
      {open && note && <p className="du-outputs-shelf-note">{note}</p>}
    </section>
  );
}

const widths = ["46%", "62%", "38%", "54%"];
/** 一件还没取到时的样子，高度和真的一行一样。 */
export function Waiting({ rows }: { rows: number }) {
  const words = useWords();
  return <div className="du-outputs-shelf-waiting">
    <VisuallyHidden role="status">{words.loading}</VisuallyHidden>
    {Array.from({ length: Math.min(rows || 4, 8) }, (_, at) => <span key={at} aria-hidden="true"><Skeleton shape="block" width={16} height={16} /><Skeleton width={widths[at % widths.length]!} /></span>)}
  </div>;
}

/** 整张只占一个 Tab 位，上下键走到哪一行，再按 Tab 才进这一行的按钮。收起的组找东西时一样找得到。 */
export function Shelf({ label, groups: given, current, findAt = 14, empty, waiting, more, className, style, ref }: ShelfProps) {
  const words = useWords();
  const root = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(root, ref);
  const [own] = useState(createShelfMemory), memory = use(Remembered) ?? own;
  const [turned, turn] = useRemembered(memory, "turned"), [extents, extend] = useRemembered(memory, "shown"), [query, find] = useRemembered(memory, "query");
  // 指针停在清单上时，后来写好的不把别的挤开，免得按到另一件上。离开以后再照新的次序排。
  const [pointed, point] = useState(false), order = useRef(new Map<string, readonly string[]>());
  const groups = pointed ? given.map((group) => ({ ...group, items: inPlace(order.current.get(group.id), group.items) })) : given;
  useLayoutEffect(() => { if (!pointed) order.current = new Map(given.map(({ id, items }) => [id, items.map((item) => item.id)])); });
  // 刚读过的那一件，回到清单时还在原处，不会又被收进“展开另外几项”里。
  const [last, keep] = useState(current ?? memory.last);
  if (current !== undefined && current !== last) keep(current);
  const stops = useStops(root, current);
  // 正开着的那一行要看得见。没有别处拿着焦点时，键盘也从它接着走。
  useEffect(() => {
    const row = current === undefined ? null : root.current?.querySelector<HTMLElement>(`[data-outputs-item="${CSS.escape(current)}"]`);
    row?.scrollIntoView({ block: "nearest" });
    if (document.activeElement === document.body) row?.focus({ preventScroll: true });
  }, [current]);
  const shown = groups.filter(({ items, note, actions }) => items.length > 0 || note || actions?.some(Boolean));
  const all = shown.flatMap(({ items }) => items), fits = textFinder(query), looking = fits !== undefined;
  const opens = useMemo(() => openApart(given.flatMap(({ items }) => items)), [given]), apart = useMemo(() => looking ? tellApart(given.flatMap(({ items }) => items)) : apartIn(given), [given, looking]);
  // 行数不多时不占地方，按 Ctrl+F 才出来，什么都没写就走开时收回去。
  const [asked, ask] = useState(false), findable = all.length > 0 && (all.length >= findAt || query !== "" || asked), finder = useRef<HTMLDivElement>(null);
  const found = fits && shown.map((group) => ({ ...group, items: group.items.filter(({ name, from = "", place = "", description = "", title = "", says = "" }) => fits([name, from, place, description, title, says].join("\n"), name)) })).filter(({ items }) => items.length);
  const field = () => finder.current?.querySelector("input"), rowStop = () => root.current?.querySelector<HTMLElement>("[data-outputs-stop][tabindex='0']");
  useEffect(() => { if (asked) field()?.focus(); }, [asked]);
  const onKeyDown = (event: KeyboardEvent<HTMLElement>) => {
    if (event.defaultPrevented || isComposing(event)) return;
    const typing = event.target === field(), plain = !event.altKey && !event.ctrlKey && !event.metaKey && !event.shiftKey;
    if (commandKey(event) && !event.shiftKey && !event.altKey && event.key.toLowerCase() === "f" && all.length > 0) { field()?.focus(); field()?.select(); ask(true); }
    else if (typing && plain && event.key === "ArrowDown") rowStop()?.focus();
    else if (typing && plain && event.key === "Enter" && hits > 0) root.current?.querySelector<HTMLElement>("[data-outputs-item]")?.click();
    else if (event.key === "Escape" && (asked || query !== "") && (typing || query !== "")) { find(""); ask(false); requestAnimationFrame(() => rowStop()?.focus()); }
    else { stops.onKeyDown(event); return; }
    event.preventDefault();
    event.stopPropagation();
  };
  const finding = all.some(({ says }) => says) ? words.shelfFindSaid : words.shelfFind;
  const hits = found ? found.reduce((sum, { items }) => sum + items.length, 0) : 0;
  useEffect(() => { memory.last = last; if (!waiting) memory.rows = all.length; });
  return (
    <div style={style} ref={outer} role="group" aria-label={label} className={cx("du-outputs-list du-outputs-shelf", className)} aria-busy={waiting || undefined} data-finds={all.length > 0 || undefined}
      onPointerEnter={(event) => point(event.pointerType === "mouse")} onPointerLeave={() => point(false)} onFocus={stops.onFocus} onKeyDown={onKeyDown}>
      {findable && <div ref={finder} className="du-outputs-shelf-find" onBlur={() => { if (query === "") ask(false); }}><SearchField size="sm" value={query} onChange={(next) => find(next)} label={finding} /></div>}
      {found ? <>
        <p className="du-outputs-shelf-note" role="status">{hits ? words.found(hits) : words.notFound(query.trim())}</p>
        {found.map(({ id, title, items }) => <section key={id} className="du-outputs-section" aria-label={title}>
          {title !== undefined && <p className="du-outputs-heading">{title}<span className="du-outputs-tally">{items.length}</span></p>}
          <ul>{items.map((item) => <Row key={item.id} item={item} apart={apart.get(item.id)} opens={undefined} current={item.id === current} last={current === undefined && item.id === last} query={query} />)}</ul>
        </section>)}
      </> : waiting ? <Waiting rows={memory.rows} /> : <>
        {!shown.length && (typeof empty === "string" ? <p className="du-outputs-shelf-note">{empty}</p> : empty)}
        {shown.map((group) => {
          const open = group.title === undefined || (turned[group.id] ?? !group.folded);
          return <Group key={group.id} group={group} apart={apart} opens={opens} current={current} last={last} open={open} turn={() => turn({ ...turned, [group.id]: !open })}
            extent={(key) => ({ shown: extents[key], onShown: (rows) => extend({ ...extents, [key]: rows }) })} />;
        })}
        {more && <button type="button" className={cx("du-outputs-more", "du-outputs-shelf-rest")} data-outputs-stop onClick={more.onMore}><Icon name="history" size="sm" />{more.label}</button>}
      </>}
    </div>
  );
}
