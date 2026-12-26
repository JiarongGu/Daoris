import type { CSSProperties } from "react";
import { normalOf, portPoint, portsOf, smoothPath, unionRects, type EdgeGeometry } from "./geometry.ts";
import { resizeDirections, type CanvasOverlay } from "./gestures.ts";
import type { SnapGap, SnapGuide } from "./snapping.ts";
import type { CanvasNode, CanvasNodeKinds, Point, Rect, ResizeDirection } from "./types.ts";
import "./canvas.css";

export interface ChromeProps {
  overlay: CanvasOverlay;
  /** 键盘连线正在预览的那条。 */
  link: { path: string; end: Point } | null;
  zoom: number;
  nodes: ReadonlyMap<string, CanvasNode>;
  rects: ReadonlyMap<string, Rect>;
  kinds: CanvasNodeKinds;
  geometries: ReadonlyMap<string, EdgeGeometry>;
  selection: readonly string[];
  hovered: string | null;
  editing: string | null;
  editable: boolean;
  /** 当前工具允许从节点边上拉出连线。 */
  offersPorts: boolean;
}

const boxStyle = (rect: Rect): CSSProperties => ({
  transform: `translate(${rect.x}px, ${rect.y}px)`, width: rect.width, height: rect.height,
});

const handleSpots: Readonly<Record<ResizeDirection, [number, number]>> = {
  nw: [0, 0], n: [0.5, 0], ne: [1, 0], e: [1, 0.5], se: [1, 1], s: [0.5, 1], sw: [0, 1], w: [0, 0.5],
};

function SizeTag({ rect }: { rect: Rect }) {
  return (
    <div className="du-canvas-size" style={{ transform: `translate(${rect.x + rect.width / 2}px, ${rect.y + rect.height}px)` }}>
      <span>{Math.round(rect.width)} × {Math.round(rect.height)}</span>
    </div>
  );
}

function Guides({ guides, gaps, zoom }: { guides: readonly SnapGuide[]; gaps: readonly SnapGap[]; zoom: number }) {
  const tick = 4 / zoom;
  return (
    <g className="du-canvas-guides" strokeWidth={1 / zoom}>
      {guides.map((guide) => guide.axis === "x"
        ? <path key={`x${guide.position}`} d={`M ${guide.position} ${guide.from} V ${guide.to}`} />
        : <path key={`y${guide.position}`} d={`M ${guide.from} ${guide.position} H ${guide.to}`} />)}
      {gaps.map((gap) => gap.axis === "x"
        ? <path key={`gx${gap.from}`} d={`M ${gap.from} ${gap.at - tick} v ${tick * 2} M ${gap.from} ${gap.at} H ${gap.to} m 0 ${-tick} v ${tick * 2}`} />
        : <path key={`gy${gap.from}`} d={`M ${gap.at - tick} ${gap.from} h ${tick * 2} M ${gap.at} ${gap.from} V ${gap.to} m ${-tick} 0 h ${tick * 2}`} />)}
    </g>
  );
}

/** 画在内容之上的一切记号：选中框、把手、连接点、参考线、正在画的东西。 */
export function WorldChrome({
  overlay, link, zoom, nodes, rects, kinds, geometries, selection, hovered, editing, editable, offersPorts,
}: ChromeProps) {
  const picked = selection.flatMap((id) => {
    const rect = rects.get(id);
    return rect ? [{ id, rect }] : [];
  });
  const single = picked.length === 1 && selection.length === 1 ? nodes.get(picked[0].id) : undefined;
  const singleRect = single && rects.get(single.id);
  const quiet = overlay.kind === "none" && editing === null && link === null;
  const handles = single && singleRect && editable && !single.locked && editing === null && (overlay.kind === "none" || overlay.kind === "resize")
    ? resizeDirections(kinds[single.type]?.resize) : [];
  const around = picked.length > 1 ? unionRects(picked.map(({ rect }) => rect)) : null;
  const edge = editable && quiet && selection.length === 1 ? geometries.get(selection[0]) : undefined;

  const open = (id: string | null | undefined): CanvasNode | undefined => {
    const node = id ? nodes.get(id) : undefined;
    return node && !node.hidden && kinds[node.type]?.connectable !== false ? node : undefined;
  };
  const offering = editable && offersPorts && quiet
    ? [...new Set([open(hovered), open(single?.id)])].filter((node): node is CanvasNode => node !== undefined) : [];
  const receiving = overlay.kind === "connect" ? open(overlay.target) : undefined;
  const receivingRect = receiving && rects.get(receiving.id);

  return (
    <div className="du-canvas-chrome">
      <svg className="du-canvas-svg" width="1" height="1" aria-hidden="true">
        {(overlay.kind === "move" || overlay.kind === "resize") && (
          <Guides guides={overlay.guides} gaps={overlay.kind === "move" ? overlay.gaps : []} zoom={zoom} />
        )}
        {overlay.kind === "connect" && (
          <g className="du-canvas-link" data-refused={overlay.target && !overlay.valid ? "" : undefined}>
            <path d={overlay.path} />
            <circle cx={overlay.end.x} cy={overlay.end.y} r={4 / zoom} />
          </g>
        )}
        {link && (
          <g className="du-canvas-link"><path d={link.path} /><circle cx={link.end.x} cy={link.end.y} r={4 / zoom} /></g>
        )}
        {overlay.kind === "draw" && <path className="du-canvas-drawing" d={smoothPath(overlay.points)} />}
      </svg>

      {around && overlay.kind !== "marquee" && <div className="du-canvas-around" style={boxStyle(around)} />}
      {overlay.kind === "marquee" && <div className="du-canvas-marquee" style={boxStyle(overlay.rect)} />}
      {overlay.kind === "create" && <><div className="du-canvas-creating" style={boxStyle(overlay.rect)} /><SizeTag rect={overlay.rect} /></>}
      {overlay.kind === "resize" && <SizeTag rect={overlay.rect} />}

      {offering.map((node) => {
        const rect = rects.get(node.id);
        return rect && portsOf(node).map((port) => {
          const at = portPoint(rect, port);
          const out = normalOf(port.side);
          return (
            <div key={`${node.id}/${port.id}`} className="du-canvas-port" data-canvas-part="port" data-node={node.id} data-port={port.id} title={port.label}
              style={{ transform: `translate(${at.x + out.x * 14 / zoom}px, ${at.y + out.y * 14 / zoom}px) translate(-50%, -50%)` }} />
          );
        });
      })}
      {receiving && receivingRect && portsOf(receiving).map((port) => {
        const at = portPoint(receivingRect, port);
        return (
          <div key={port.id} className="du-canvas-port-target" data-active={overlay.kind === "connect" && overlay.port === port.id ? "" : undefined}
            style={{ transform: `translate(${at.x}px, ${at.y}px) translate(-50%, -50%)` }} />
        );
      })}

      {single && singleRect && handles.map((direction) => {
        const [x, y] = handleSpots[direction];
        return (
          <div key={direction} className="du-canvas-handle" data-canvas-part="resize" data-node={single.id} data-direction={direction}
            style={{ transform: `translate(${singleRect.x + singleRect.width * x}px, ${singleRect.y + singleRect.height * y}px) translate(-50%, -50%)` }} />
        );
      })}
      {edge && (["source", "target"] as const).map((end) => (
        <div key={end} className="du-canvas-edge-end" data-canvas-part="edge-end" data-edge={selection[0]} data-end={end}
          style={{ transform: `translate(${edge[end].x}px, ${edge[end].y}px) translate(-50%, -50%)` }} />
      ))}
    </div>
  );
}
