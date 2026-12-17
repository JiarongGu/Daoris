import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import "./treegrid.css";

type Item = { id: string; name: string; children: string[]; cells: ReactNode[] };

export function Treegrid({ label, roots, items, target, arrived, toggle }: {
  label: string; roots: string[]; items: Map<string, Item>; target?: string; arrived: () => void;
  toggle: (name: string, open: boolean, change: () => void) => ReactNode;
}) {
  const grid = useRef<HTMLDivElement>(null);
  const [closed, collapse] = useState(new Set<string>());
  const [active, select] = useState<string>();
  const visible: { item: Item; parent?: string; level: number }[] = [];
  function visit(id: string, level: number, parent?: string) {
    const item = items.get(id);
    if (!item) return;
    visible.push({ item, level, parent });
    if (!closed.has(id) || target) for (const child of item.children) visit(child, level + 1, id);
  }
  for (const id of roots) visit(id, 1);
  const current = visible.some(v => v.item.id === active) ? active : visible[0]?.item.id;
  function focus(id?: string) {
    return id ? grid.current?.querySelector<HTMLElement>(`[data-row="${CSS.escape(id)}"]`) : null;
  }
  useLayoutEffect(() => {
    if (!target) return;
    const row = focus(target);
    if (!row) return;
    collapse(new Set());
    const detail = row.querySelector("details");
    if (detail) detail.open = true;
    (detail?.querySelector("summary") ?? row).focus();
    row.scrollIntoView({ block: "nearest" });
    arrived();
  }, [target, items]);
  return <div role="treegrid" ref={grid} aria-label={label} className="treegrid">
    {visible.map(({ item: { id, name, cells, children }, level, parent }, index) => {
      const open = children.length ? !!target || !closed.has(id) : undefined;
      function change() {
        const next = new Set(closed);
        if (open) next.add(id); else next.delete(id);
        collapse(next);
      }
      return <div role="row" data-row={id} key={id} aria-level={level} aria-expanded={open}
        style={{ paddingInlineStart: `min(calc(${level - 1} * var(--space-4)), 18%)` }}
        tabIndex={current === id ? 0 : -1} onFocus={() => select(id)}
        onKeyDown={event => {
          if (event.target !== event.currentTarget || event.nativeEvent.isComposing || event.keyCode === 229) return;
          let to: string | undefined;
          switch (event.key) {
            case "Home": to = roots[0]; break;
            case "End": to = visible.at(-1)?.item.id; break;
            case "ArrowUp": to = visible[index - 1]?.item.id; break;
            case "ArrowDown": to = visible[index + 1]?.item.id; break;
            case "ArrowLeft": if (open) change(); else to = parent; break;
            case "ArrowRight": if (open === false) change(); else to = children[0]; break;
            case "Enter": if (!event.repeat) event.currentTarget.querySelector("summary")?.click(); break;
            default: return;
          }
          event.preventDefault();
          if (to) focus(to)?.focus();
        }}>
        <div role="gridcell">{open !== undefined && toggle(name, open, change)}</div>
        {cells.map((cell, i) => <div role="gridcell" key={i}>{cell}</div>)}
      </div>;
    })}
  </div>;
}
