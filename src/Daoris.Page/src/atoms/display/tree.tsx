import { useMemo, useRef, useState } from "react";
import type { Tone, Visit } from "../../core/display.ts";
import { Icon } from "../icon.tsx";
import { ToneMark } from "./tone.tsx";
import { Anchor } from "./link.tsx";
import "./tree.css";

export interface TreeNode { label: string; note?: string; tone: Tone; to?: string; folded: boolean; children: TreeNode[] }
interface Line { node: TreeNode; key: string; parent?: string; depth: number; at: number; of: number; open: boolean }

/// Things inside one another. It is one stop for the keyboard: up and down walk the lines, right opens or goes in, left closes or goes out,
/// and Enter follows a line that leads somewhere. What the person opened stays as they left it while the content changes.
export function Tree({ nodes, visit }: { nodes: TreeNode[]; visit: Visit }) {
  const [turned, turn] = useState<ReadonlyMap<string, boolean>>(new Map());
  const [current, go] = useState<string>();
  const list = useRef<HTMLUListElement>(null);
  const lines = useMemo(() => {
    const found: Line[] = [];
    const walk = (of: TreeNode[], depth: number, parent?: string) => {
      const same = new Map<string, number>();
      of.forEach((node, at) => {
        // A line is known by its words and not by its place, so one that arrives above does not shift what is open.
        const again = same.get(node.label) ?? 0;
        same.set(node.label, again + 1);
        const key = `${parent ?? ""}/${node.to ?? node.label}#${again}`;
        const open = node.children.length > 0 && (turned.get(key) ?? !node.folded);
        found.push({ node, key, parent, depth, at: at + 1, of: of.length, open });
        if (open) walk(node.children, depth + 1, key);
      });
    };
    walk(nodes, 0);
    return found;
  }, [nodes, turned]);
  const stop = lines.some(line => line.key === current) ? current : lines[0]?.key;
  const set = (key: string, open: boolean) => turn(new Map(turned).set(key, open));
  const focus = (line?: Line) => {
    if (!line) return;
    go(line.key);
    list.current?.children[lines.indexOf(line)]?.querySelector<HTMLElement>("[role=treeitem]")?.focus();
  };
  return <ul className="shown-tree" role="tree" ref={list}>{lines.map((line, i) => {
    const { node, key, depth, open } = line;
    const branch = node.children.length > 0;
    return <li key={key} role="none">
      <div role="treeitem" aria-level={depth + 1} aria-posinset={line.at} aria-setsize={line.of} aria-expanded={branch ? open : undefined}
        tabIndex={key === stop ? 0 : -1} style={{ paddingInlineStart: `calc(var(--space-2) + ${depth} * var(--space-5))` }}
        onFocus={() => go(key)}
        onClick={event => {
          if (branch && !(event.target as Element).closest("a")) set(key, !open);
        }}
        onKeyDown={event => {
          // Pressed with the pointer, a link keeps the focus and its own Enter.
          if (event.altKey || event.ctrlKey || event.metaKey || event.target !== event.currentTarget && event.key === "Enter") return;
          if (event.key === "ArrowDown") focus(lines[i + 1]);
          else if (event.key === "ArrowUp") focus(lines[i - 1]);
          else if (event.key === "Home") focus(lines[0]);
          else if (event.key === "End") focus(lines.at(-1));
          else if (event.key === "ArrowRight") { if (branch && !open) set(key, true); else if (open) focus(lines[i + 1]); }
          else if (event.key === "ArrowLeft") { if (open) set(key, false); else focus(lines.find(other => other.key === line.parent)); }
          else if (event.key === "Enter" && node.to !== undefined) event.currentTarget.querySelector("a")?.click();
          else if ((event.key === "Enter" || event.key === " ") && branch) set(key, !open);
          else return;
          event.preventDefault();
        }}>
        <span className="shown-twist" data-open={open || undefined}>{branch && <Icon name="chevron" />}</span>
        <ToneMark tone={node.tone} />
        <span className="shown-tree-label">{node.to === undefined ? node.label : <Anchor look="row" stop={false} to={node.to} visit={visit}>{node.label}</Anchor>}</span>
        {node.note && <small>{node.note}</small>}
      </div>
    </li>;
  })}</ul>;
}
