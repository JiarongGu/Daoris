import {
  Children, Fragment, isValidElement, useEffect, useId, useImperativeHandle, useLayoutEffect, useRef, useState,
  type CSSProperties, type ReactElement, type ReactNode, type Ref,
} from "react";
import { useLabels } from "../core/labels";
import { cx, useEvent } from "../core/react";
import { ResizeEdge, type EdgePhase } from "./ResizeEdge";
import { drag, solve, type PaneSpec, type SplitLayout } from "./solve";
import "../core/tokens.css";
import "./split.css";

export type { SplitLayout } from "./solve";

export interface SplitPanelProps {
  id: string;
  /** Its name, for the line that sizes it. */
  label?: string;
  /** Pixels. A pane that grows may leave it out. */
  defaultSize?: number;
  min?: number;
  max?: number;
  /** Takes up the room the others leave. Without one that grows, the last pane does. */
  grow?: boolean;
  /** Can be folded away by its line, by Enter on the line, or by the caller. */
  collapsible?: boolean;
  /** What stays of it when folded: 0, or the width of a row of icons. */
  collapsedSize?: number;
  /** Held by the caller together with `onCollapsedChange`. */
  collapsed?: boolean;
  defaultCollapsed?: boolean;
  onCollapsedChange?: (collapsed: boolean) => void;
  className?: string;
  style?: CSSProperties;
  children?: ReactNode;
}

/** One pane of a `Split`. It is read by the split and draws nothing alone, so it has to be the split's own child. */
export function SplitPanel(_: SplitPanelProps): ReactNode { return null; }

export interface SplitHandle {
  collapse: (id: string) => void;
  expand: (id: string) => void;
  toggle: (id: string) => void;
  /** Every pane back to its first size. */
  reset: () => void;
  layout: () => SplitLayout;
}

export interface SplitProps {
  /** Side by side, or one above another. */
  orientation?: "horizontal" | "vertical";
  /** The sizes kept from last time. */
  defaultLayout?: SplitLayout;
  /** Held by the caller. `Dock` does this. */
  layout?: SplitLayout;
  /** Told when a line has been let go or a pane folded, not on every step of a drag. */
  onLayoutChange?: (layout: SplitLayout) => void;
  /** Draws a hairline between panes. Without it the lines show only under the pointer. */
  lines?: boolean;
  disabled?: boolean;
  className?: string;
  style?: CSSProperties;
  ref?: Ref<SplitHandle>;
  children: ReactNode;
}

const specOf = (props: SplitPanelProps, last: boolean, lonely: boolean): PaneSpec => ({
  id: props.id, min: props.min ?? 80, max: props.max ?? Infinity, initial: props.defaultSize ?? null, grow: props.grow ?? (lonely && last),
  collapsible: !!props.collapsible, rail: props.collapsedSize ?? 0,
});

/** Panes with lines between them that can be moved. Sizes are pixels, since a list of names wants its width and not a part of the window. */
export function Split({ orientation = "horizontal", defaultLayout, layout: held, onLayoutChange, lines = true, disabled, className, style, ref, children }: SplitProps) {
  const labels = useLabels(), id = useId(), root = useRef<HTMLDivElement>(null), upright = orientation === "horizontal";
  const panels = Children.toArray(children).filter((child): child is ReactElement<SplitPanelProps> => isValidElement(child) && child.type === SplitPanel);
  const lonely = !panels.some(panel => panel.props.grow);
  const specs = panels.map((panel, at) => specOf(panel.props, at === panels.length - 1, lonely));
  const [total, setTotal] = useState(0);
  const [own, setOwn] = useState<SplitLayout>(() => defaultLayout ?? { sizes: {}, collapsed: panels.filter(panel => panel.props.defaultCollapsed).map(panel => panel.props.id) });
  // While a line is dragged its sizes are only drawn. The caller hears of them when it is let go.
  const [live, setLive] = useState<SplitLayout | null>(null), began = useRef<{ sizes: number[]; collapsed: readonly string[] } | null>(null);
  const kept = live ?? held ?? own;
  const settled = panels.filter(({ props }) => props.collapsed ?? (held ?? own).collapsed.includes(props.id)).map(panel => panel.props.id);
  const collapsed = live?.collapsed ?? settled, layout: SplitLayout = { sizes: kept.sizes, collapsed };
  const layoutNow = useRef(layout);
  layoutNow.current = layout;
  const sizes = total ? solve(total, specs, layout) : null;

  useLayoutEffect(() => {
    const node = root.current!;
    const read = () => setTotal(orientation === "horizontal" ? node.clientWidth : node.clientHeight);
    read();
    const watch = new ResizeObserver(read);
    watch.observe(node);
    return () => watch.disconnect();
  }, [orientation]);

  const keep = useEvent((next: SplitLayout) => {
    setOwn(next);
    for (const { props } of panels) {
      const folded = next.collapsed.includes(props.id);
      if (folded !== settled.includes(props.id)) props.onCollapsedChange?.(folded);
    }
    onLayoutChange?.(next);
  });
  const fold = useEvent((pane: string, folded: boolean) => {
    const { sizes: before, collapsed: now } = layoutNow.current;
    keep({ sizes: before, collapsed: folded ? [...new Set([...now, pane])] : now.filter(other => other !== pane) });
  });
  const reset = useEvent(() => keep({ sizes: {}, collapsed: panels.filter(panel => panel.props.defaultCollapsed).map(panel => panel.props.id) }));
  useImperativeHandle(ref, () => ({
    collapse: pane => fold(pane, true), expand: pane => fold(pane, false),
    toggle: pane => fold(pane, !layoutNow.current.collapsed.includes(pane)), reset, layout: () => layoutNow.current,
  }), [fold, reset]);

  const move = (line: number, phase: EdgePhase, delta: number) => {
    if (phase === "start") { began.current = sizes && { sizes, collapsed }; return; }
    const start = began.current;
    if (!start) return;
    if (phase === "cancel") { began.current = null; setLive(null); return; }
    const next = drag(start.sizes, specs, start.collapsed, line, delta);
    // A folded pane keeps the size it had, to come back to.
    const named = { ...kept.sizes };
    specs.forEach((spec, at) => { if (!next.collapsed.includes(spec.id)) named[spec.id] = next.sizes[at]!; });
    const made: SplitLayout = { sizes: named, collapsed: next.collapsed };
    if (phase === "end") { began.current = null; setLive(null); keep(made); } else setLive(made);
  };

  // Folding glides. A dragged line and a window that changes do not: they have to stay under the hand.
  const folds = settled.join("\n"), [seen, setSeen] = useState(folds), [gliding, setGliding] = useState(false);
  if (seen !== folds) { setSeen(folds); setGliding(!live); }
  useEffect(() => {
    if (!gliding) return;
    const later = setTimeout(() => setGliding(false), 240);
    return () => clearTimeout(later);
  }, [gliding, folds]);

  return <div ref={root} className={cx("du-navigation-scope du-navigation-split", className)} data-orientation={orientation} data-lines={lines ? "" : undefined} data-gliding={gliding ? "" : undefined} style={style}>
    {panels.map((panel, at) => {
      const { props } = panel, spec = specs[at]!, folded = collapsed.includes(spec.id), size = sizes?.[at];
      const next = panels[at + 1], first = specs[at + 1];
      // The line belongs to the pane that keeps its own size: the one before it, unless that one only fills what is left.
      const mine = !first || !spec.grow || first.grow, ruled = mine ? spec : first, name = (mine ? props.label : next?.props.label) ?? ruled.id;
      const value = sizes?.[mine ? at : at + 1] ?? ruled.initial ?? 0, room = sizes && first ? sizes[at]! + sizes[at + 1]! - (mine ? first.min : spec.min) : ruled.max;
      const foldable = spec.collapsible ? spec.id : first?.collapsible ? first.id : null;
      return <Fragment key={spec.id}>
        <div id={`${id}-${spec.id}`} className={cx("du-navigation-split-pane", props.className)} data-collapsed={folded ? "" : undefined} data-pane={spec.id}
          // Folded to nothing, it is out of the way of the keyboard too.
          inert={folded && spec.rail === 0}
          style={{ ...props.style, flex: size === undefined ? spec.grow ? "1 1 0" : `0 1 ${folded ? spec.rail : spec.initial ?? spec.min}px` : `0 0 ${size}px` }}>{props.children}</div>
        {first && <ResizeEdge className="du-navigation-split-edge" upright={upright} disabled={disabled} label={(upright ? labels.resize : labels.resizeRow)(name)} controls={`${id}-${ruled.id}`}
          value={value} min={ruled.collapsible ? ruled.rail : ruled.min} max={Math.min(ruled.max, room)} way={mine ? 1 : -1}
          onMove={(phase, delta) => move(at, phase, delta)} onReset={reset}
          onToggle={foldable ? () => fold(foldable, !collapsed.includes(foldable)) : undefined} />}
      </Fragment>;
    })}
  </div>;
}
