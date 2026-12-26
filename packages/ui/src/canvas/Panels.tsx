import { useMergedRef } from "../foundation/hooks.ts";
import type { RootProps } from "../foundation/utils.ts";
import { Fragment, useEffect, useId, useLayoutEffect, useMemo, useRef, useState, type HTMLAttributes, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { IconButton } from "../foundation/Button.tsx";
import { cx, hueOf, Icon, isComposing, Shortcut } from "./base.ts";
import { nameOf, useCanvas } from "./context.ts";
import { updateEdges, updateNodeData } from "./document.ts";
import { clamp, containsPoint, inflate, toScreen, unionRects, visibleRect } from "./geometry.ts";
import { CanvasIcon, type CanvasIconName } from "./icons.tsx";
import { StripRule, ToolButton, ToolStrip } from "./Strip.tsx";
import { canvasShortcuts, labelIn, type CanvasShortcut } from "./words.ts";
import type { AlignHow, CanvasEdge, CanvasTone, EdgeShape, Point, Rect, Size } from "./types.ts";
import "./canvas.css";

export type PanelPosition =
  | "top-left" | "top" | "top-right" | "left" | "right" | "bottom-left" | "bottom" | "bottom-right";

export interface CanvasPanelProps extends HTMLAttributes<HTMLDivElement>, Pick<RootProps, "ref"> {
  position: PanelPosition;
}

/** 浮在画布边上的一格。里面的点按、滚动和拖动都不影响画布。 */
export function CanvasPanel({ position, className, ref, ...rest }: CanvasPanelProps) {
  return <div ref={ref} {...rest} className={cx("du-canvas-panel", className)} data-position={position} data-canvas-ui="" />;
}

// ---- tools ----

export interface CanvasToolbarProps extends RootProps {
  orientation?: "horizontal" | "vertical";
  size?: "sm" | "md";
  /** 带上撤回和重做。画布接了 history 才会出现。 */
  showHistory?: boolean;
  /** 接在后面的自己的按钮，用 ToolButton。 */
  children?: ReactNode;
}

/** 单击换工具，双击连续使用。 */
export function CanvasToolbar({ orientation = "horizontal", size = "md", showHistory = true, children, className, style, ref }: CanvasToolbarProps) {
  const { tools, tool, toolStays, history, editable, text, actions } = useCanvas();
  return (
    <ToolStrip className={className} style={style} ref={ref} label={text.tools} orientation={orientation} data-size={size}>
      {tools.map((item, index) => {
        const active = item.id === tool.id;
        return (
          <Fragment key={item.id}>
            {index > 0 && item.group !== tools[index - 1].group && <StripRule />}
            <ToolButton icon={item.icon} label={[labelIn(item.label, text), active && toolStays && text.toolStays].filter(Boolean).join(" · ")} shortcut={item.shortcut}
              pressed={active} stays={active && toolStays} onClick={() => actions.setTool(item.id)}
              onDoublePress={item.behavior === "select" || item.behavior === "pan" ? undefined : () => actions.setTool(item.id, true)} />
          </Fragment>
        );
      })}
      {showHistory && history && editable && (
        <>
          <StripRule />
          <ToolButton icon={<Icon name="undo" size="lg" />} shortcut="mod+z" disabled={!history.canUndo} onClick={actions.undo}
            label={history.canUndo && history.undoLabel ? text.undoWhat(history.undoLabel) : text.undo} />
          <ToolButton icon={<Icon name="redo" size="lg" />} shortcut="mod+shift+z" disabled={!history.canRedo} onClick={actions.redo}
            label={history.canRedo && history.redoLabel ? text.redoWhat(history.redoLabel) : text.redo} />
        </>
      )}
      {children && <><StripRule />{children}</>}
    </ToolStrip>
  );
}

// ---- zoom ----

export function ZoomControls({ orientation = "horizontal", className, style, ref }: { orientation?: "horizontal" | "vertical" } & RootProps) {
  const { viewport, minZoom, maxZoom, selection, rects, text, actions } = useCanvas();
  const picked = selection.filter((id) => rects.has(id));
  const percent = `${Math.round(viewport.zoom * 100)}%`;
  return (
    <ToolStrip className={className} style={style} ref={ref} label={text.zoom} orientation={orientation} data-size="sm">
      <ToolButton icon={<Icon name="minus" size="md" />} label={text.zoomOut} shortcut="mod+-" disabled={viewport.zoom <= minZoom + 0.001}
        onClick={() => actions.zoomBy(0.8)} />
      <ToolButton icon={<span className="du-canvas-percent">{percent}</span>} label={`${percent}，${text.zoomReset}`} shortcut="mod+0"
        onClick={() => actions.zoomTo(1)} />
      <ToolButton icon={<Icon name="plus" size="md" />} label={text.zoomIn} shortcut="mod+plus" disabled={viewport.zoom >= maxZoom - 0.001}
        onClick={() => actions.zoomBy(1.25)} />
      <ToolButton icon={<Icon name="fit" size="md" />} label={picked.length > 0 ? text.fitSelection : text.fit}
        shortcut={picked.length > 0 ? "shift+2" : "shift+1"} onClick={() => actions.fit(picked.length > 0 ? picked : undefined)} />
    </ToolStrip>
  );
}

// ---- mini map ----

export interface MiniMapProps extends RootProps {
  width?: number;
  height?: number;
}

/** 点一下去那里，拖动视野框平移，滚轮缩放。 */
export function MiniMap({ width = 172, height = 116, className, style, ref }: MiniMapProps) {
  const { nodes, rects, kinds, viewport, size, selection, text, actions } = useCanvas();
  // The scale holds still while dragging; otherwise the map would run from the pointer.
  const [held, setHeld] = useState<Rect | null>(null);
  const grip = useRef<Point>({ x: 0, y: 0 });
  const picked = useMemo(() => new Set(selection), [selection]);
  const shown = useMemo(() => [...nodes.values()].filter((node) => !node.hidden)
    .sort((a, b) => Number(kinds[b.type]?.container === true) - Number(kinds[a.type]?.container === true)), [nodes, kinds]);
  const seen = visibleRect(viewport, size);
  const content = useMemo(() => unionRects(shown.flatMap((node) => rects.get(node.id) ?? [])), [shown, rects]);
  const whole = unionRects(content ? [content, seen] : [seen])!;
  const world = held ?? inflate(whole, Math.max(whole.width, whole.height, 1) * 0.04);
  const scale = Math.min(width / Math.max(world.width, 1), height / Math.max(world.height, 1));
  const shiftX = (width - world.width * scale) / 2 - world.x * scale;
  const shiftY = (height - world.height * scale) / 2 - world.y * scale;

  const worldAt = (event: PointerEvent<SVGSVGElement>): Point => {
    const box = event.currentTarget.getBoundingClientRect();
    return { x: (event.clientX - box.left - shiftX) / scale, y: (event.clientY - box.top - shiftY) / scale };
  };
  const go = (event: PointerEvent<SVGSVGElement>) => {
    const at = worldAt(event);
    actions.centerOn({ x: at.x - grip.current.x, y: at.y - grip.current.y }, false);
  };
  const onPointerDown = (event: PointerEvent<SVGSVGElement>) => {
    if (event.button !== 0) return;
    const at = worldAt(event);
    grip.current = containsPoint(seen, at)
      ? { x: at.x - seen.x - seen.width / 2, y: at.y - seen.y - seen.height / 2 } : { x: 0, y: 0 };
    event.currentTarget.setPointerCapture(event.pointerId);
    setHeld(world);
    go(event);
  };
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    const moves: Record<string, () => void> = {
      ArrowLeft: () => actions.panBy(80, 0),
      ArrowRight: () => actions.panBy(-80, 0),
      ArrowUp: () => actions.panBy(0, 80),
      ArrowDown: () => actions.panBy(0, -80),
      Home: () => actions.fit(),
      "+": () => actions.zoomBy(1.25),
      "=": () => actions.zoomBy(1.25),
      "-": () => actions.zoomBy(0.8),
    };
    const move = moves[event.key];
    if (!move) return;
    event.preventDefault();
    move();
  };

  return (
    <div style={style} ref={ref} className={cx("du-canvas-minimap", className)} role="group" aria-label={text.miniMap} tabIndex={0} data-canvas-ui="" data-canvas-minimap="" onKeyDown={onKeyDown}>
      <svg width={width} height={height} aria-hidden="true" onPointerDown={onPointerDown}
        onPointerMove={(event) => { if (held && event.currentTarget.hasPointerCapture(event.pointerId)) go(event); }}
        onPointerUp={() => setHeld(null)} onPointerCancel={() => setHeld(null)} onLostPointerCapture={() => setHeld(null)}>
        {shown.map((node) => {
          const rect = rects.get(node.id);
          if (!rect) return null;
          const tone = (node.data as { tone?: CanvasTone } | null)?.tone;
          return (
            <rect key={node.id} className="du-canvas-minimap-node" data-tone={tone} data-container={kinds[node.type]?.container ? "" : undefined}
              data-selected={picked.has(node.id) ? "" : undefined} rx={1.5}
              x={rect.x * scale + shiftX} y={rect.y * scale + shiftY}
              width={Math.max(2, rect.width * scale)} height={Math.max(2, rect.height * scale)} />
          );
        })}
        <rect className="du-canvas-minimap-view" rx={3} x={seen.x * scale + shiftX} y={seen.y * scale + shiftY}
          width={Math.max(4, seen.width * scale)} height={Math.max(4, seen.height * scale)} />
      </svg>
    </div>
  );
}

// ---- something that follows a place in the world ----

export interface CanvasFloatProps extends Omit<HTMLAttributes<HTMLDivElement>, "style">, Pick<RootProps, "style" | "ref"> {
  /** 世界坐标里的一块；浮层停在它上方，放不下就到下方。 */
  bounds: Rect;
  /** 与那块地方隔开多少像素。 */
  gap?: number;
}

export function CanvasFloat({ bounds, gap = 30, className, style, ref, ...rest }: CanvasFloatProps) {
  const { viewport, size } = useCanvas();
  const element = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(element, ref);
  const [own, setOwn] = useState<Size | null>(null);
  useLayoutEffect(() => {
    if (!element.current) return;
    const next = { width: element.current.offsetWidth, height: element.current.offsetHeight };
    setOwn((old) => old && old.width === next.width && old.height === next.height ? old : next);
  });
  const width = own?.width ?? 0;
  const height = own?.height ?? 0;
  const at = toScreen(bounds, viewport);
  const right = at.x + bounds.width * viewport.zoom;
  const bottom = at.y + bounds.height * viewport.zoom;
  const above = at.y - height - gap;
  const below = bottom + gap;
  const y = above >= 8 ? above : below + height <= size.height - 8 ? below : 8;
  const x = clamp((at.x + right - width) / 2, 8, Math.max(8, size.width - width - 8));
  // Once its place has left the view, the float would only hover over unrelated content.
  const away = at.x > size.width || at.y > size.height || right < 0 || bottom < 0;
  return (
    <div {...rest} ref={outer} className={cx("du-canvas-float", className)} data-canvas-ui="" style={{
      transform: `translate(${Math.round(x)}px, ${Math.round(y)}px)`, visibility: own && !away ? undefined : "hidden", ...style,
    }} />
  );
}

export interface ToneButtonsProps {
  tones: readonly CanvasTone[];
  value: CanvasTone | undefined;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  onSelect: (tone: CanvasTone) => void;
}

/** 一枚色块，按下后在原处展开成一排。 */
export function ToneButtons({ tones, value, open, onOpenChange, onSelect }: ToneButtonsProps) {
  const { text } = useCanvas();
  return (
    <>
      <ToolButton icon={<span className="du-canvas-swatch" data-tone={value ?? "neutral"} />} label={text.color} open={open}
        onClick={() => onOpenChange(!open)} />
      {open && tones.map((tone) => (
        <ToolButton key={tone} icon={<span className="du-canvas-swatch" data-tone={tone} />} label={text.tone[tone]} pressed={tone === value}
          onClick={() => onSelect(tone)} />
      ))}
    </>
  );
}

// ---- selection bar ----

export interface CanvasSelectionBarProps {
  /** 可选的颜色；给空数组就不出现。 */
  tones?: readonly CanvasTone[];
  /** 接在后面的自己的动作，用 ToolButton。 */
  children?: ReactNode | ((selection: readonly string[]) => ReactNode);
}

export const canvasTones: readonly CanvasTone[] = ["neutral", "accent", "sand", "sage", "sky", "plum"];

const aligns: readonly { how: AlignHow; icon: CanvasIconName; words: "alignLeft" | "alignCenter" | "alignRight" | "alignTop" | "alignMiddle" | "alignBottom" }[] = [
  { how: "left", icon: "alignLeft", words: "alignLeft" },
  { how: "center", icon: "alignCenter", words: "alignCenter" },
  { how: "right", icon: "alignRight", words: "alignRight" },
  { how: "top", icon: "alignTop", words: "alignTop" },
  { how: "middle", icon: "alignMiddle", words: "alignMiddle" },
  { how: "bottom", icon: "alignBottom", words: "alignBottom" },
];

/** 跟着所选内容走的一条工具：节点给对齐、颜色、前后，连线给线形、箭头。 */
export function CanvasSelectionBar(props: CanvasSelectionBarProps) {
  const { selection, busy, editing, editable } = useCanvas();
  if (!editable || busy || editing !== null || selection.length === 0) return null;
  return <Bar key={selection.join("\n")} {...props} />;
}

/** 按下的那枚按钮随之换掉时，把焦点留在工具条里。 */
export function useKeepFocus() {
  const strip = useRef<HTMLDivElement>(null);
  const wanted = useRef(false);
  useLayoutEffect(() => {
    if (!wanted.current) return;
    wanted.current = false;
    strip.current?.querySelector<HTMLElement>("button")?.focus();
  });
  return { strip, keep: () => { wanted.current = true; } };
}

function Bar({ tones = canvasTones, children }: CanvasSelectionBarProps) {
  const { document, nodes, rects, geometries, selection, kinds, text, actions } = useCanvas();
  const { strip, keep } = useKeepFocus();
  const [coloring, setColoring] = useState(false);

  const picked = selection.flatMap((id) => nodes.get(id) ?? []);
  const edges = document.edges.filter((edge) => selection.includes(edge.id));
  const ids = picked.map((node) => node.id);
  const locked = picked.length > 0 && picked.every((node) => node.locked);
  const bounds = unionRects(picked.flatMap((node) => rects.get(node.id) ?? []))
    ?? unionRects(edges.flatMap((edge) => {
      const middle = geometries.get(edge.id)?.middle;
      return middle ? [{ ...middle, width: 0, height: 0 }] : [];
    }));
  if (!bounds) return null;

  const tonal = picked.filter((node) => kinds[node.type]?.tones && !node.locked);
  const colorable = tones.length > 0 && (tonal.length > 0 || (picked.length === 0 && edges.length > 0));
  const toneNow: CanvasTone | undefined = (tonal[0]?.data as { tone?: CanvasTone } | undefined)?.tone ?? edges[0]?.tone;
  const paint = (tone: CanvasTone) => {
    actions.commit((now) => updateEdges(updateNodeData(now, tonal.map((node) => node.id), { tone }), edges.map((edge) => edge.id), { tone }),
      { kind: "style", label: text.styled, ids: selection });
    setColoring(false);
    keep();
  };
  const lock = (locked: boolean) => {
    actions.lock(locked, ids);
    keep();
  };
  const restyle = (patch: Partial<Omit<CanvasEdge, "id">>) =>
    actions.commit((now) => updateEdges(now, edges.map((edge) => edge.id), patch), { kind: "style", label: text.styled, ids: selection });
  const reverse = () => actions.commit((now) => ({
    ...now,
    edges: now.edges.map((edge) => selection.includes(edge.id)
      ? { ...edge, source: edge.target, target: edge.source, sourcePort: edge.targetPort, targetPort: edge.sourcePort } : edge),
  }), { kind: "style", label: text.styled, ids: selection });

  const extra = typeof children === "function" ? children(selection) : children;
  const shape = edges[0]?.shape ?? "curve";
  const arrow = edges[0]?.arrow ?? "end";

  return (
    <CanvasFloat bounds={bounds} onKeyDown={(event) => {
      if (event.key !== "Escape" || event.isDefaultPrevented()) return;
      event.preventDefault();
      if (coloring) {
        setColoring(false);
        keep();
      } else {
        actions.focus();
      }
    }}>
      <ToolStrip ref={strip} label={text.selectionBar} data-size="sm">
        {locked ? (
          <ToolButton icon={<Icon name="unlock" size="md" />} label={text.unlock} onClick={() => lock(false)} />
        ) : (
          <>
            {colorable && <ToneButtons tones={tones} value={toneNow} open={coloring} onOpenChange={setColoring} onSelect={paint} />}
            {!coloring && picked.length > 1 && (
              <>
                {colorable && <StripRule />}
                {aligns.map(({ how, icon, words }) => (
                  <ToolButton key={how} icon={<CanvasIcon name={icon} />} label={text[words]} onClick={() => actions.align(how)} />
                ))}
                {picked.length > 2 && (
                  <>
                    <StripRule />
                    <ToolButton icon={<CanvasIcon name="distributeX" />} label={text.distributeX} onClick={() => actions.distribute("x")} />
                    <ToolButton icon={<CanvasIcon name="distributeY" />} label={text.distributeY} onClick={() => actions.distribute("y")} />
                  </>
                )}
                <StripRule />
              </>
            )}
            {!coloring && picked.length > 0 && (
              <>
                {picked.length === 1 && (
                  <>
                    {colorable && <StripRule />}
                    <ToolButton icon={<CanvasIcon name="front" />} label={text.toFront} shortcut="]" onClick={() => actions.order("front")} />
                    <ToolButton icon={<CanvasIcon name="back" />} label={text.toBack} shortcut="[" onClick={() => actions.order("back")} />
                  </>
                )}
                <ToolButton icon={<Icon name="copy" size="md" />} label={text.duplicate} shortcut="mod+d" onClick={() => actions.duplicate()} />
                <ToolButton icon={<Icon name="lock" size="md" />} label={text.lock} onClick={() => lock(true)} />
              </>
            )}
            {!coloring && picked.length === 0 && edges.length > 0 && (
              <>
                {colorable && <StripRule />}
                {(["curve", "step", "straight"] as const satisfies readonly EdgeShape[]).map((item) => (
                  <ToolButton key={item} icon={<CanvasIcon name={item} />} label={text[item]} pressed={shape === item} onClick={() => restyle({ shape: item })} />
                ))}
                <StripRule />
                <ToolButton icon={<Icon name="arrowRight" size="md" />} label={text.arrow} pressed={arrow !== "none"}
                  onClick={() => restyle({ arrow: arrow === "none" ? "end" : "none" })} />
                <ToolButton icon={<CanvasIcon name="dashed" />} label={text.dashed} pressed={edges[0].dashed === true}
                  onClick={() => restyle({ dashed: edges[0].dashed ? undefined : true })} />
                <ToolButton icon={<Icon name="swap" size="md" />} label={text.reverse} onClick={reverse} />
                {edges.length === 1 && (
                  <ToolButton icon={<Icon name="text" size="md" />} label={text.editLabel} shortcut="enter" onClick={() => actions.startEditing(edges[0].id)} />
                )}
              </>
            )}
            {!coloring && extra && <><StripRule />{extra}</>}
            {!coloring && (
              <><StripRule /><ToolButton icon={<Icon name="trash" size="md" />} label={text.remove} shortcut="delete" danger onClick={() => actions.remove()} /></>
            )}
          </>
        )}
      </ToolStrip>
    </CanvasFloat>
  );
}

// ---- finder ----

export interface CanvasFinderProps extends RootProps {
  /** 除了名字，还可以从哪些字里找。 */
  wordsOf?: (id: string) => string;
  limit?: number;
}

/** 按名字找节点，边打边看，回车过去。画布里按 Ctrl/⌘ + F 打开。 */
export function CanvasFinder({ wordsOf, limit = 8, className, style, ref }: CanvasFinderProps) {
  const { root, nodes, kinds, text, actions } = useCanvas();
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [at, setAt] = useState(0);
  const field = useRef<HTMLInputElement>(null);
  const list = useId();

  useEffect(() => {
    const element = root.current;
    if (!element) return;
    const onKey = (event: globalThis.KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey || event.key.toLowerCase() !== "f") return;
      event.preventDefault();
      setOpen(true);
      field.current?.focus();
      field.current?.select();
    };
    element.addEventListener("keydown", onKey);
    return () => element.removeEventListener("keydown", onKey);
  }, [root]);
  useLayoutEffect(() => { if (open) field.current?.focus(); }, [open]);

  const wanted = query.trim().toLocaleLowerCase();
  const found = open && wanted ? [...nodes.values()].flatMap((node) => {
    if (node.hidden) return [];
    const name = nameOf(node, kinds, text);
    return `${name}\n${wordsOf?.(node.id) ?? ""}`.toLocaleLowerCase().includes(wanted) ? [{ id: node.id, name, kind: labelIn(kinds[node.type]?.label ?? text.node, text) }] : [];
  }) : [];
  const shown = found.slice(0, limit);
  const active = shown[Math.min(at, shown.length - 1)];

  const close = () => {
    setOpen(false);
    setQuery("");
    setAt(0);
  };
  const go = (id: string) => {
    close();
    actions.focusNode(id);
    actions.centerOn(id);
  };
  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (isComposing(event)) return;
    if (event.key === "Escape") {
      close();
      actions.focus();
    } else if (event.key === "Enter") {
      if (active) go(active.id);
    } else if (shown.length > 0 && (event.key === "ArrowDown" || event.key === "ArrowUp")) {
      setAt((Math.min(at, shown.length - 1) + (event.key === "ArrowDown" ? 1 : -1) + shown.length) % shown.length);
    } else {
      return;
    }
    event.preventDefault();
    event.stopPropagation();
  };

  if (!open) {
    return (
      <ToolStrip className={className} style={style} ref={ref} label={text.finder} data-size="sm">
        <ToolButton icon={<Icon name="search" size="md" />} label={text.finder} shortcut="mod+f" onClick={() => setOpen(true)} />
      </ToolStrip>
    );
  }
  return (
    <div style={style} ref={ref} className={cx("du-canvas-finder", className)} onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) close(); }}>
      <label className="du-canvas-finder-field">
        <Icon name="search" size="md" />
        <input ref={field} value={query} type="text" role="combobox" aria-label={text.finder} placeholder={text.finderPlaceholder} autoComplete="off" spellCheck={false}
          aria-expanded={shown.length > 0} aria-controls={list} aria-autocomplete="list" aria-activedescendant={active ? `${list}-${active.id}` : undefined}
          onChange={(event) => { setQuery(event.target.value); setAt(0); }} onKeyDown={onKeyDown} />
        <IconButton size="sm" icon="close" label={text.close} onClick={() => { close(); actions.focus(); }} />
      </label>
      <ul id={list} role="listbox" aria-label={text.finder} hidden={shown.length === 0}>
        {shown.map((item) => (
          <li key={item.id} id={`${list}-${item.id}`} role="option" aria-selected={item === active}
            onPointerMove={() => setAt(shown.indexOf(item))} onPointerDown={(event) => event.preventDefault()} onClick={() => go(item.id)}>
            <span>{item.name}</span>{item.kind && <small>{item.kind}</small>}
          </li>
        ))}
      </ul>
      {wanted && <p role="status">{found.length === 0 ? text.finderNone : text.finderCount(found.length)}</p>}
    </div>
  );
}

// ---- help ----

export interface CanvasHelpProps extends RootProps {
  /** 换成自己的一套说明。 */
  groups?: readonly { title: string; items: readonly CanvasShortcut[] }[];
}

/** 快捷键一览。画布里按 ? 打开。 */
export function CanvasHelp({ groups: own, className, style, ref }: CanvasHelpProps) {
  const { root, text } = useCanvas(), groups = own ?? canvasShortcuts(text);
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  const outer = useMergedRef(box, ref);
  const panel = useId();
  useEffect(() => {
    const element = root.current;
    if (!element) return;
    const onKey = (event: globalThis.KeyboardEvent) => {
      if (event.key !== "?" || event.ctrlKey || event.metaKey || (event.target as Element).closest("input, textarea, [contenteditable]")) return;
      event.preventDefault();
      setOpen((was) => !was);
    };
    element.addEventListener("keydown", onKey);
    return () => element.removeEventListener("keydown", onKey);
  }, [root]);
  useEffect(() => {
    if (!open) return;
    const outside = (event: globalThis.PointerEvent) => { if (!box.current?.contains(event.target as Node)) setOpen(false); };
    document.addEventListener("pointerdown", outside, true);
    return () => document.removeEventListener("pointerdown", outside, true);
  }, [open]);
  return (
    <div style={style} ref={outer} className={cx("du-canvas-help", className)} onKeyDown={(event) => {
      if (event.key !== "Escape" || !open) return;
      event.preventDefault();
      event.stopPropagation();
      setOpen(false);
    }}>
      {open && (
        <section id={panel} aria-label={text.help} className="du-canvas-help-panel" data-canvas-scroll="" tabIndex={-1}>
          {groups.map((group) => (
            <div key={group.title}>
              <h3>{group.title}</h3>
              <dl>
                {group.items.map((item) => (
                  <div key={item.keys + item.does}><dt>{item.does}</dt><dd><Shortcut keys={item.keys} /></dd></div>
                ))}
              </dl>
            </div>
          ))}
        </section>
      )}
      <ToolStrip label={text.help} data-size="sm">
        <ToolButton icon={<Icon name="keyboard" size="md" />} label={text.help} shortcut="?" open={open} onClick={() => setOpen((was) => !was)} />
      </ToolStrip>
    </div>
  );
}

// ---- presence ----

export interface CanvasPeer {
  id: string;
  name: string;
  /** 指针的世界坐标；不在画布上就不给。 */
  cursor?: Point | null;
  selection?: readonly string[];
  /** 正在做的事，跟在名字后面。 */
  doing?: string;
  /** 1 到 8 号分类色；不给就按名字定。 */
  hue?: number;
}

/** 一起在画布上的人和助手：指针、名字、各自选中的东西。 */
export function CanvasPresence({ peers, className, style, ref }: { peers: readonly CanvasPeer[] } & RootProps) {
  const { rects, viewport } = useCanvas();
  return (
    <div style={style} ref={ref} className={cx("du-canvas-presence", className)} aria-hidden="true">
      {peers.map((peer) => {
        const hue = peer.hue ?? hueOf(peer.name);
        const at = peer.cursor && toScreen(peer.cursor, viewport);
        return (
          <Fragment key={peer.id}>
            {peer.selection?.map((id) => {
              const rect = rects.get(id);
              if (!rect) return null;
              const corner = toScreen(rect, viewport);
              return (
                <div key={id} className="du-canvas-peer-pick" data-hue={hue} style={{
                  transform: `translate(${corner.x - 4}px, ${corner.y - 4}px)`, width: rect.width * viewport.zoom + 8, height: rect.height * viewport.zoom + 8,
                }} />
              );
            })}
            {at && (
              <div className="du-canvas-peer" data-hue={hue} style={{ transform: `translate(${at.x}px, ${at.y}px)` }}>
                <svg width="16" height="18" viewBox="0 0 16 18"><path d="M1.5 1.5 14 7.6 8.6 9.4 6 15Z" /></svg>
                <span>{peer.name}{peer.doing && <small>{peer.doing}</small>}</span>
              </div>
            )}
          </Fragment>
        );
      })}
    </div>
  );
}
