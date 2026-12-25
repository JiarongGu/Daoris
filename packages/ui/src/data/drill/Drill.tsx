import { createContext, use, useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { useControlled, useElementSize } from "../../foundation/hooks.ts";
import { cx, isComposing, scrollerOf } from "../../foundation/utils.ts";
import { useDataWords } from "../core/words.tsx";
import "../styles/base.css";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import "../styles/panel.css";

/** 钻到了哪里。整条路径是普通数据，可以放进网址或存起来。 */
export interface DrillStep<State = unknown> { key: string; label: string; state?: State }

export interface Drill<State = unknown> {
  trail: readonly DrillStep<State>[];
  current: DrillStep<State>;
  depth: number;
  /** 刚才是往里还是往外，决定过场的方向。 */
  way: "in" | "out";
  enter: (step: DrillStep<State>) => void;
  back: () => void;
  /** 回到第几层，0 是最外层。 */
  to: (depth: number) => void;
}

const DrillContext = createContext<Drill | null>(null);

export interface DrillOptions<State> { root: DrillStep<State>; trail?: readonly DrillStep<State>[]; onTrailChange?: (trail: readonly DrillStep<State>[]) => void }

export function useDrill<State = unknown>({ root, trail: given, onTrailChange }: DrillOptions<State>): Drill<State> {
  const [inner, setInner] = useControlled<readonly DrillStep<State>[]>(given, [], onTrailChange);
  const [way, setWay] = useState<"in" | "out">("in");
  const to = useCallback((depth: number) => { setWay("out"); setInner(inner.slice(0, Math.max(0, depth))); }, [inner, setInner]);
  const trail = useMemo(() => [root, ...inner], [root, inner]);
  return { trail, way, depth: inner.length, current: trail[trail.length - 1]!, enter: useCallback((step) => { setWay("in"); setInner([...inner, step]); }, [inner, setInner]), back: useCallback(() => { if (inner.length) to(inner.length - 1); }, [inner, to]), to };
}

/** 在 DrillStage 里面任何一层，直接拿到进出的动作。 */
export function useDrillStage<State = unknown>(): Drill<State> {
  const drill = use(DrillContext);
  if (!drill) throw new Error("useDrillStage 要在 DrillStage 里面用");
  return drill as Drill<State>;
}

export interface DrillTrailProps<State = unknown> { drill: Drill<State>; /** 最多显示几层，中间的收进菜单。 */ limit?: number; children?: ReactNode; className?: string }

/** 当前位置。每一层都能点回去，太深时中间的收起来。 */
export function DrillTrail<State>({ drill, limit = 4, children, className }: DrillTrailProps<State>) {
  const w = useDataWords();
  const { trail } = drill, last = trail.length - 1;
  const folded = trail.length > limit ? trail.slice(1, trail.length - limit + 2) : [];
  return <nav className={cx("du-data-trail", className)} aria-label={w.trail}>
    {last > 0 && <IconButton size="xs" icon="chevronLeft" label={w.back} shortcut="alt+left" onClick={drill.back} />}
    <ol>{trail.map((step, index) => {
      if (folded.includes(step)) return index === 1 ? <li key=":folded"><Icon name="chevronRight" size="xs" /><MenuButton size="xs" label={w.others(folded.length)} entries={folded.map((one) => ({ id: one.key, label: one.label, onSelect: () => drill.to(trail.indexOf(one)) }))} /></li> : null;
      return <li key={`${index}-${step.key}`}>{index > 0 && <Icon name="chevronRight" size="xs" />}{index === last ? <strong aria-current="page">{step.label}</strong> : <button type="button" onClick={() => drill.to(index)}>{step.label}</button>}</li>;
    })}</ol>
    {children && <span className="du-data-trail-end">{children}</span>}
  </nav>;
}

export interface DrillStageProps<State> { drill: Drill<State>; children: (step: DrillStep<State>, depth: number) => ReactNode; className?: string }

/**
 * 一层一屏。进去时焦点落到新的一层，回来时回到原来点的地方，滚动位置也还在。
 * Alt 加左方向键返回。
 */
export function DrillStage<State>({ drill, children, className }: DrillStageProps<State>) {
  const root = useRef<HTMLDivElement>(null);
  const kept = useRef(new Map<number, { focus: HTMLElement | null; mark: string | null; scroll: number }>());
  const before = useRef(drill.depth);
  const { depth, way } = drill;
  /* 离开一层之前记下焦点。元素会被卸下，所以另记一个能再找到它的名字。 */
  const remember = () => {
    const focus = root.current?.contains(document.activeElement) ? document.activeElement as HTMLElement : null;
    kept.current.set(before.current, { focus, mark: focus?.getAttribute("data-drill") ?? focus?.getAttribute("aria-label") ?? focus?.textContent ?? null, scroll: root.current ? scrollerOf(root.current).scrollTop : 0 });
  };
  useLayoutEffect(() => {
    if (before.current === depth) return;
    const from = before.current;
    before.current = depth;
    const node = root.current;
    if (!node) return;
    const memory = depth < from ? kept.current.get(depth) : undefined;
    const scroller = scrollerOf(node);
    if (memory && scroller) scroller.scrollTop = memory.scroll;
    else if (scroller && node.getBoundingClientRect().top < 0) node.scrollIntoView({ block: "start" });
    const again = memory?.mark ? [...node.querySelectorAll<HTMLElement>("button, a, [tabindex]")].find((item) => (item.getAttribute("data-drill") ?? item.getAttribute("aria-label") ?? item.textContent) === memory.mark) : undefined;
    (again ?? node.firstElementChild as HTMLElement | null)?.focus({ preventScroll: true });
  }, [depth]);
  const wrapped = { ...drill, enter: (step: DrillStep<State>) => { remember(); drill.enter(step); } };
  return <DrillContext value={wrapped as unknown as Drill}><div ref={root} className={cx("du-data-stage", className)} onClickCapture={remember} onKeyDownCapture={(event) => { if (event.key === "Enter" || event.key === " ") remember(); }}
    onKeyDown={(event) => { if (event.key === "ArrowLeft" && event.altKey && depth > 0 && !isComposing(event)) { event.preventDefault(); drill.back(); } }}>
    <div key={`${depth}-${drill.current.key}`} className="du-data-stage-view" data-way={way} tabIndex={-1} aria-label={drill.current.label} role="group">{children(drill.current, depth)}</div>
  </div></DrillContext>;
}

export interface DetailPaneProps {
  /** 左边的列表或表格。 */
  children: ReactNode;
  /** 右边的详情。没有就不显示这一栏。 */
  detail: ReactNode | null;
  title?: ReactNode;
  onClose: () => void;
  /** 给了就有上一条、下一条。 */
  onStep?: (step: -1 | 1) => void;
  position?: { at: number; total: number };
  actions?: ReactNode;
  width?: number;
  defaultWidth?: number;
  onWidthChange?: (width: number) => void;
  minWidth?: number;
  /** 总宽不够这么多时，详情盖在列表上面。 */
  overlayAt?: number;
  className?: string;
}

/** 列表旁的详情。中间的边可以拖，也可以聚焦后用方向键；窄处变成盖上来的一层。 */
export function DetailPane({ children, detail, title, onClose, onStep, position, actions, width: givenWidth, defaultWidth = 360, onWidthChange, minWidth = 280, overlayAt = 720, className }: DetailPaneProps) {
  const w = useDataWords();
  const root = useRef<HTMLDivElement>(null), pane = useRef<HTMLElement>(null), opener = useRef<HTMLElement | null>(null);
  const size = useElementSize(root);
  const [width, setWidth] = useControlled(givenWidth, defaultWidth, onWidthChange);
  const open = detail !== null && detail !== undefined, over = size !== undefined && size.width < overlayAt;
  const most = Math.max(minWidth, (size?.width ?? 1200) - 320), now = Math.min(most, Math.max(minWidth, width));
  useEffect(() => {
    if (!open) { if (opener.current?.isConnected) opener.current.focus({ preventScroll: true }); opener.current = null; return; }
    opener.current ??= document.activeElement as HTMLElement | null;
    // 并排时焦点留在列表，可以接着用方向键往下看；盖上来时焦点要进去。
    if (over) pane.current?.focus({ preventScroll: true });
  }, [open, over]);
  const drag = (event: PointerEvent<HTMLElement>) => {
    event.preventDefault();
    const target = event.currentTarget, from = event.clientX, start = now;
    target.setPointerCapture(event.pointerId);
    const move = (next: globalThis.PointerEvent) => setWidth(Math.round(Math.min(most, Math.max(minWidth, start + from - next.clientX))));
    const up = () => { target.removeEventListener("pointermove", move); target.removeEventListener("lostpointercapture", up); };
    target.addEventListener("pointermove", move); target.addEventListener("lostpointercapture", up);
  };
  const resize = (event: KeyboardEvent) => {
    const next = event.key === "ArrowLeft" ? now + 24 : event.key === "ArrowRight" ? now - 24 : event.key === "Home" ? most : event.key === "End" ? minWidth : null;
    if (next === null) return;
    event.preventDefault(); event.stopPropagation();
    setWidth(Math.min(most, Math.max(minWidth, next)));
  };
  return <div ref={root} className={cx("du-data-split-view", className)} data-open={open || undefined} data-over={over || undefined}>
    <div className="du-data-split-main" inert={open && over}>{children}</div>
    {open && !over && <span className="du-data-split-bar" role="separator" aria-orientation="vertical" aria-label={w.resizePane} aria-valuemin={minWidth} aria-valuemax={most} aria-valuenow={now} tabIndex={0} onPointerDown={drag} onKeyDown={resize} onDoubleClick={() => setWidth(defaultWidth)} />}
    {open && <aside ref={pane} className="du-data-pane" tabIndex={-1} aria-label={typeof title === "string" ? title : undefined} style={over ? undefined : { width: now }}
      onKeyDown={(event) => { if (isComposing(event)) return; if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); onClose(); } else if (event.altKey && onStep && (event.key === "ArrowUp" || event.key === "ArrowDown")) { event.preventDefault(); onStep(event.key === "ArrowUp" ? -1 : 1); } }}>
      <header>{over && <IconButton size="sm" icon="chevronLeft" label={w.back} onClick={onClose} />}<div className="du-data-pane-title">{title}</div>{actions}
        {onStep && <><IconButton size="xs" icon="chevronUp" label={w.previousItem} shortcut="alt+up" disabled={position && position.at <= 1} onClick={() => onStep(-1)} /><IconButton size="xs" icon="chevronDown" label={w.nextItem} shortcut="alt+down" disabled={position && position.at >= position.total} onClick={() => onStep(1)} /></>}
        {!over && <IconButton size="xs" icon="close" label={w.closeDetail} shortcut="Esc" onClick={onClose} />}</header>
      <div className="du-data-pane-body">{detail}</div>
      {position && <footer>{w.positionOf(position.at, position.total)}</footer>}
    </aside>}
  </div>;
}
