import { memo, useCallback, useLayoutEffect, useMemo, useRef, type CSSProperties } from "react";
import type { CanvasActions } from "./context.ts";
import type { EdgeGeometry } from "./geometry.ts";
import { InlineText } from "./InlineText.tsx";
import { UnknownNode } from "./Nodes.tsx";
import { labelIn, type CanvasWords } from "./words.ts";
import type { CanvasEdge, CanvasNode, CanvasNodeKind, DropPlacement } from "./types.ts";
import "./canvas.css";

export interface NodeViewProps {
  node: CanvasNode;
  kind: CanvasNodeKind | undefined;
  name: string;
  selected: boolean;
  editing: boolean;
  editable: boolean;
  /** 整个画布只有一个节点占 Tab 位。 */
  tabbable: boolean;
  drop: DropPlacement | undefined;
  linking: "target" | "refused" | undefined;
  text: CanvasWords;
  actions: CanvasActions;
  observe: (element: HTMLElement) => () => void;
  /** 改内容；新建后第一次写的字与新建算同一步。 */
  update: (id: string, data: object, label?: string) => void;
  finishEditing: (id: string, refocus: boolean) => void;
}

export const NodeView = memo(function NodeView({
  node, kind, name, selected, editing, editable, tabbable, drop, linking, text, actions, observe, update, finishEditing,
}: NodeViewProps) {
  const element = useRef<HTMLDivElement>(null);
  const { id } = node;
  const measured = node.width === undefined || node.height === undefined;
  useLayoutEffect(() => measured && element.current ? observe(element.current) : undefined, [measured, id, observe]);

  const change = useCallback((data: object, label?: string) => update(id, data, label), [id, update]);
  const start = useCallback(() => actions.startEditing(id), [id, actions]);
  const finish = useCallback((refocus: boolean) => finishEditing(id, refocus), [id, finishEditing]);
  const style = useMemo<CSSProperties>(() => ({
    transform: `translate(${node.x}px, ${node.y}px)`, width: node.width, height: node.height,
  }), [node.x, node.y, node.width, node.height]);
  const Body = kind?.component;

  return (
    <div ref={element} className="du-canvas-node" data-canvas-part="node" data-node={id} data-kind={node.type}
      data-container={kind?.container ? "" : undefined} data-selected={selected ? "" : undefined}
      data-editing={editing ? "" : undefined} data-locked={node.locked ? "" : undefined} data-drop={drop} data-linking={linking}
      role="group" aria-roledescription={labelIn(kind?.label ?? text.node, text)} aria-label={node.locked ? `${name}，${text.lockedNote}` : name}
      tabIndex={tabbable ? 0 : -1} style={style}>
      {Body
        ? <Body node={node} selected={selected} editing={editing} readOnly={!editable} update={change} startEditing={start} finishEditing={finish} />
        : <UnknownNode type={node.type} />}
    </div>
  );
});

export interface EdgeViewProps {
  edge: CanvasEdge;
  geometry: EdgeGeometry;
  selected: boolean;
  hidden: boolean;
}

export const EdgeView = memo(function EdgeView({ edge, geometry, selected, hidden }: EdgeViewProps) {
  const weight = edge.weight ?? 1.5;
  return (
    <g className="du-canvas-edge" data-selected={selected ? "" : undefined} data-tone={edge.tone} data-faded={hidden ? "" : undefined}>
      <path className="du-canvas-edge-hit" data-canvas-part="edge" data-edge={edge.id} d={geometry.path} />
      <path className="du-canvas-edge-line" d={geometry.path} strokeWidth={weight}
        strokeDasharray={edge.dashed ? `${weight * 3.4} ${weight * 3}` : undefined} />
      {geometry.arrows && <path className="du-canvas-edge-line" d={geometry.arrows} strokeWidth={weight} />}
    </g>
  );
});

export interface EdgeLabelProps {
  edge: CanvasEdge;
  geometry: EdgeGeometry;
  selected: boolean;
  editing: boolean;
  text: CanvasWords;
  update: (id: string, label: string) => void;
  finishEditing: (id: string, refocus: boolean) => void;
}

export const EdgeLabel = memo(function EdgeLabel({ edge, geometry, selected, editing, text, update, finishEditing }: EdgeLabelProps) {
  return (
    <div className="du-canvas-edge-label" data-canvas-part="edge" data-edge={edge.id} data-selected={selected ? "" : undefined}
      data-tone={edge.tone} style={{ transform: `translate(${geometry.middle.x}px, ${geometry.middle.y}px) translate(-50%, -50%)` }}>
      <InlineText value={edge.label ?? ""} editing={editing} label={text.edgeLabel} placeholder={editing ? text.edgeLabel : ""}
        onCommit={(label) => update(edge.id, label)} onFinish={(refocus) => finishEditing(edge.id, refocus)} />
    </div>
  );
});
