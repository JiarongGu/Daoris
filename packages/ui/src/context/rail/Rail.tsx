// 会话旁边的一窄栏：几组平铺的单行，组与组之间只有一条细线。一行就是一件能打开的东西，常用的动作在行尾，不用再进一层。
import { Children, createContext, use, useId, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type MouseEvent, type ReactNode } from "react";
import { useControlled, useLatest, useRoving } from "../../foundation/hooks.ts";
import { Icon, renderIcon, type IconSource } from "../../foundation/Icon.tsx";
import { MeterTrack, type MeterTrackProps } from "../../foundation/MeterTrack.tsx";
import { cx, isComposing, type Tone, type RootProps } from "../../foundation/utils.ts";
import { useContextWords } from "../core/words.tsx";
import { ArrangingContext, RailMenu, useArranging, type RailArrangement } from "./Arrange.tsx";
import "../parts/parts.css";
import "./rail.css";

/** 哪几组收起、哪几组展开，按组的编号记。没记的按那一组自己的 `startsFolded`。 */
export type RailFolds = Readonly<Record<string, boolean>>;

const Folds = createContext<{ closed: RailFolds; turn: (id: string, fold: boolean, all: boolean) => void } | null>(null);

// 上下键走过每一组的标题和每一行，放在这一栏里的产出清单也是行。收起来的不停，行尾的动作和行下展开的内容仍用 Tab。
const stops = ":is([data-rail-stop], [data-outputs-stop]):not([hidden] *)";

export interface ContextRailProps extends RootProps {
  /** 这一栏是什么，给读屏听。 */
  label: string;
  /** 给了就由宿主记着，换一段会话、重启之后都还是那样。 */
  closed?: RailFolds;
  onClosedChange?: (folded: RailFolds) => void;
  /** 人排的先后和藏起来的组，由宿主记着。 */
  arrangement?: RailArrangement;
  /** 给了才能整理：拖标题、Alt 加上下键、标题旁的菜单，和栏底的恢复。 */
  onArrangementChange?: (arrangement: RailArrangement) => void;
  /** 每个孩子是一组 `RailSection`，自己决定画不画的用 `RailSlot` 包一层。 */
  children?: ReactNode;
}

export function ContextRail({ label, closed, onClosedChange, arrangement, onArrangementChange, children, className,  }: ContextRailProps) {
  const root = useRef<HTMLDivElement>(null);
  const [now, set] = useControlled<RailFolds>(closed, {}, onClosedChange);
  const turn = useLatest((section: string, fold: boolean, all: boolean) => {
    const ids = all ? [...root.current?.querySelectorAll<HTMLElement>("[data-rail-section]") ?? []].map(({ dataset }) => dataset.railSection!) : [section];
    set(before => ({ ...before, ...Object.fromEntries(ids.map(each => [each, fold])) }));
  });
  const group = useMemo(() => ({ closed: now, turn }), [now, turn]);
  const move = useRoving({ selector: stops, orientation: "vertical", loop: false });
  const { arranging, placed, foot } = useArranging(root, children, arrangement, onArrangementChange), free = onArrangementChange !== undefined;
  return (
    <Folds value={group}>
      <div ref={root} role="group" aria-label={label} className={cx("du-context du-context-rail", className)} onKeyDown={move}>
        <ArrangingContext value={free ? arranging : null}>{free ? placed : children}</ArrangingContext>
        {free && foot}
      </div>
    </Folds>
  );
}

export interface RailSectionProps extends RootProps<HTMLElement> {
  /** 记住收起与否时认它。 */
  id: string;
  /** 不给标题就没有可收的头，只是细线隔开的一组。 */
  title?: string;
  /** 跟在标题后面，收起时也看得见，例如“2 / 5”。 */
  count?: ReactNode;
  /** 收起以后替内容说一句，例如文件夹的名字。 */
  summary?: ReactNode;
  /** 指针停在标题上时的说明。 */
  hint?: string;
  startsFolded?: boolean;
  /** 里面有事等着人。藏起来的也照样显出来，等处理完再藏。 */
  needed?: boolean;
  /** 标题右边的按钮，用小号的 `IconButton`。 */
  actions?: ReactNode;
  children?: ReactNode;
}

/** 一组。没有内容可说的组不要画出来，由宿主决定。 */
export function RailSection({ id, title, count, summary, hint, startsFolded = false, needed = false, actions, children, className, style, ref }: RailSectionProps) {
  const rail = use(Folds), arranging = use(ArrangingContext), know = arranging?.know, [own, setOwn] = useState(startsFolded);
  const name = useId(), body = useId();
  const folded = title !== undefined && (rail ? rail.closed[id] ?? startsFolded : own);
  const away = title !== undefined && !needed && !!arranging?.hidden.includes(id);
  useLayoutEffect(() => title === undefined ? undefined : know?.(id, { title, needed }), [know, id, title, needed]);
  // 按住 Alt 点一组的标题，所有的组跟着它一起收起或展开。
  const turn = (event: MouseEvent) => {
    if (arranging?.dragged(event)) return;
    if (rail) rail.turn(id, !folded, event.altKey); else setOwn(!folded);
  };
  return (
    <section style={style} ref={ref} data-rail-section={title === undefined ? undefined : id} data-drag={arranging?.mark(id)} hidden={away} aria-labelledby={title === undefined ? undefined : name} className={cx(!rail && "du-context", "du-context-rail-section", className)}>
      {title !== undefined && (
        <header className="du-context-rail-head">
          <h2>
            <button type="button" data-rail-stop="" aria-expanded={!folded} aria-controls={body} title={hint} onClick={turn}
              aria-keyshortcuts={arranging ? "Alt+ArrowUp Alt+ArrowDown" : undefined} {...arranging?.grip(id)}>
              <span id={name} className="du-context-rail-title">{title}</span>
              {count !== undefined && <span className="du-context-rail-count">{count}</span>}
              <span className="du-context-rail-turn"><Icon name="chevronRight" size="xs" /></span>
              {folded && summary && <span className="du-context-rail-summary">{summary}</span>}
            </button>
          </h2>
          {arranging && <RailMenu id={id} title={title} needed={needed} by={arranging} />}
          {actions && <span className="du-context-rail-head-acts">{actions}</span>}
        </header>
      )}
      <div id={body} hidden={folded} className="du-context-rail-body">{children}</div>
    </section>
  );
}

export interface RailRowsProps {
  /** 每个孩子是一行 `RailRow`，空的自动略过。 */
  children?: ReactNode;
  /** 先放出几行。只多一行时直接放出来，不为它多要一次点击。 */
  most?: number;
  /** 替“还有几项”说得更具体，例如“已完成（4）”。 */
  more?: string;
  /** 次序有意义：一件工作怎样从一个人手里到下一个人手里。记号之间连一条细线。 */
  ordered?: boolean;
}

export interface RailFact { id: string; label: string; value: ReactNode; /** 放在末尾的按钮，例如复制，用小号的 `IconButton`。 */ action?: ReactNode }

/** 一组下面的几项事实，写全，可以选中：完整路径、怎样处理文件。单行里放不下、又不必一直看见的放这里。 */
export function RailFacts({ facts, className, style, ref }: { facts: readonly RailFact[] } & RootProps<HTMLDListElement>) {
  return <dl style={style} ref={ref} className={cx("du-context-rail-facts", className)}>{facts.map(({ id, label, value, action }) => <div key={id}><dt>{label}</dt><dd>{value}</dd>{action}</div>)}</dl>;
}

/** 一列行。没放出来的仍在页面里，只是藏着。 */
export function RailRows({ children, most, more, ordered }: RailRowsProps) {
  const { rail: words } = useContextWords();
  const [all, showAll] = useState(false), rest = useId();
  const rows = Children.toArray(children), first = most === undefined || rows.length <= most + 1 ? rows.length : most;
  const List = ordered ? "ol" : "ul", look = { className: "du-context-rail-rows", "data-ordered": ordered || undefined };
  return (
    <>
      {first > 0 && <List {...look}>{rows.slice(0, first)}</List>}
      {rows.length > first && <>
        <List {...look} id={rest} hidden={!all}>{rows.slice(first)}</List>
        <button type="button" data-rail-stop="" className="du-context-rail-more" aria-expanded={all} aria-controls={rest} onClick={() => showAll(!all)}>
          {all ? words.less : more ?? words.more(rows.length - first)}
        </button>
      </>}
    </>
  );
}

export interface RailRowProps extends RootProps<HTMLLIElement> {
  icon?: IconSource;
  /** 代替图标，例如智能体的头像。20 像素见方。 */
  mark?: ReactNode;
  label: ReactNode;
  /** 同一行里浅色的补充，放不下时先让它。 */
  detail?: ReactNode;
  /** 和标题一起按的下文，从标题的起点排到行尾。 */
  description?: ReactNode;
  /** 有下级时，行下面多一行：`said` 说下级怎样，按它展开和收起。记号不让位，点标题仍打开这一项。 */
  disclosure?: { label: string; said: string; open: boolean; change: (expanded: boolean) => void };
  /** 行尾的数字、时间或百分比。指到这一行时让给动作。 */
  figure?: ReactNode;
  /** 行下面的原话，最多两行。 */
  note?: ReactNode;
  /** 补充和数字的语气。要人处理的用 warning，做不下去的用 danger。 */
  tone?: Tone;
  /** 记在这一行的 `data-state` 上，给宿主和样式认。 */
  state?: string;
  /** 就是正在看的这一个。 */
  current?: boolean;
  /** 没有放得下的全文，例如完整路径。 */
  hint?: string;
  /** 行下面的一条细线，用掉了多少。 */
  meter?: Pick<MeterTrackProps, "share" | "label" | "text" | "tone">;
  /** 不给就只是一行字，不能按。 */
  onOpen?: () => void;
  /** 记在按钮的 `data-command` 上，给宿主找到它。 */
  command?: string | undefined;
  /** 行尾的按钮，用小号的 `IconButton`。指到或走到这一行时才显出来。 */
  actions?: ReactNode;
  /** 动作一直看得见，例如它已经展开了什么。 */
  acting?: boolean;
  /** 在行下面就地展开的内容。 */
  children?: ReactNode;
}

export function RailRow({ icon, mark, label, detail, description, disclosure, figure, note, tone = "neutral", state, current, hint, meter, onOpen, command, actions, acting, children, className, style, ref }: RailRowProps) {
  const acts = Children.toArray(actions).length;
  const line = <>
    {(mark || icon) && <span className="du-context-rail-mark">{mark ?? renderIcon(icon, "md")}</span>}
    <span className="du-context-rail-words"><span className="du-context-rail-label">{label}</span>{detail && <span className="du-context-rail-detail">{detail}</span>}</span>
    {figure !== undefined && figure !== null && <span className="du-context-rail-figure">{figure}</span>}
    {description && <span className="du-context-rail-description">{description}</span>}
  </>;
  return (
    <li style={style} ref={ref} data-state={state} data-tone={tone} data-current={current || undefined} className={cx("du-context-rail-row", className)}>
      <div className="du-context-rail-line" data-acts={acts || undefined} data-acting={acting || undefined} style={acts ? { "--_acts": acts } as CSSProperties : undefined}>
        {onOpen ? <button type="button" data-rail-stop="" data-command={command} aria-current={current ? "page" : undefined} title={hint} className="du-context-rail-open" onClick={onOpen}
          aria-expanded={disclosure?.open} onKeyDown={disclosure && (event => {
            if (event.altKey || event.ctrlKey || event.metaKey || isComposing(event) || !["ArrowLeft", "ArrowRight"].includes(event.key)) return;
            event.preventDefault();
            disclosure.change(event.key === "ArrowRight");
          })}>{line}</button>
          : <div title={hint} className="du-context-rail-open">{line}</div>}
        {acts > 0 && <span className="du-context-rail-acts">{actions}</span>}
      </div>
      {meter && <div className="du-context-rail-meter"><MeterTrack size="sm" {...meter} /></div>}
      {note && <p className="du-context-rail-note">{note}</p>}
      {disclosure && <button type="button" className="du-context-rail-more du-context-rail-fold" title={disclosure.label} aria-label={`${disclosure.said} · ${disclosure.label}`} aria-expanded={disclosure.open}
        onClick={() => disclosure.change(!disclosure.open)}>{disclosure.said}<Icon name={disclosure.open ? "chevronDown" : "chevronRight"} size="xs" /></button>}
      {children && <div className="du-context-rail-under">{children}</div>}
    </li>
  );
}
