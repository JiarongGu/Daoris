import type { RootProps } from "../../foundation/utils.ts";
import { useId, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import {
  Button, clamp, cx, InlineMessage, isComposing, largestCrop, moveCrop, place, resizeCrop, Segmented, useActing, useControlled, useDrag, useSize, type CropHandle,
} from "../base.ts";
import { contains, mostlyIn, nudge, rectBetween, targetAt, within } from "../core/region.ts";
import type { CaptureTarget, Handled, Point, Rect, RegionMode, RegionPick, Size } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import "./region.css";

export interface RegionPickerProps extends RootProps {
  /** 整个桌面有多大，像素。结果里的位置都按它算，与这里画多大无关。 */
  desktop: Size;
  /** 定格下来的桌面画面。宿主把透明窗口盖在桌面上时不用给。 */
  src?: string;
  /** 代替 src 的内容，例如自己画的桌面。放大镜只在有 src 时出现。 */
  backdrop?: ReactNode;
  /** 能点中的窗口和屏幕，从前到后排。 */
  targets?: readonly CaptureTarget[];
  modes?: readonly RegionMode[];
  mode?: RegionMode;
  defaultMode?: RegionMode;
  onModeChange?: (mode: RegionMode) => void;
  /** 现在的框，桌面像素。null 是还没有选。 */
  value?: Rect | null;
  defaultValue?: Rect | null;
  onChange?: (rect: Rect | null) => void;
  /** review 松手后还能调整，再按“使用”；release 松手就用。 */
  confirm?: "review" | "release";
  /** 比这还小的框当作手滑，像素。默认 8。 */
  least?: number;
  /** 工具条里多出来的按钮，例如标注、识字、延时。 */
  tools?: ReactNode | ((pick: RegionPick) => ReactNode);
  /** 用这一块。真正的截图由宿主去做。 */
  onSelect: (pick: RegionPick) => Handled;
  onCancel?: () => void;
}

const every: readonly RegionMode[] = ["region", "window", "screen"];
const handles: readonly CropHandle[] = ["nw", "n", "ne", "e", "se", "s", "sw", "w"];
const arrows: Record<string, [number, number] | undefined> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };
/* 放大镜：边长与倍数。 */
const LENS = 108;
const ZOOM = 3;
const nothing: readonly CaptureTarget[] = [];

/** 截屏时选范围：拖出一块，点一个窗口，或者整块屏幕。键盘能做完全部步骤。 */
export function RegionPicker({
  desktop, src, backdrop, targets = nothing, modes = every, mode, defaultMode, onModeChange, value, defaultValue = null, onChange,
  confirm = "review", least = 8, tools, onSelect, onCancel, className, style, ref,
}: RegionPickerProps) {
  const words = useCompanionWords();
  const hint = useId();
  const acting = useActing(words.failed);
  const stage = useSize<HTMLDivElement>();
  const bar = useRef<HTMLDivElement>(null);
  const [now, setMode] = useControlled<RegionMode>(mode, defaultMode ?? modes[0] ?? "region", onModeChange);
  const [rect, setRect] = useControlled<Rect | null>(value, defaultValue, onChange);
  const [picked, setPicked] = useState<string>();
  const [at, setAt] = useState<Point | null>(null);
  const [dragging, setDragging] = useState(false);

  const scale = desktop.width > 0 ? stage.size.width / desktop.width : 0;
  const windows = useMemo(() => targets.filter((target) => target.kind === "window" && target.rect && !target.minimized), [targets]);
  const choices = useMemo(() => {
    if (now !== "screen") return windows;
    const screens = targets.filter((target) => target.kind === "screen" && target.rect);
    return screens.length ? screens : [{ id: "", kind: "screen", title: words.region.whole, rect: { x: 0, y: 0, ...desktop } } satisfies CaptureTarget];
  }, [now, targets, windows, desktop, words]);
  const open = choices.filter((target) => !target.unavailable);
  const target = picked === undefined ? undefined : choices.find((choice) => choice.id === picked);
  const under = at && !rect && !dragging ? targetAt(at, choices) : undefined;
  const pick = rect ? pickOf(rect, target) : undefined;

  function pickOf(area: Rect, chosen: CaptureTarget | undefined): RegionPick {
    const found = chosen ?? mostlyIn(area, windows);
    return { kind: chosen?.kind ?? "region", rect: area, ...(found ? { target: found } : {}) };
  }
  const frame = (next: Rect | null) => { acting.clear(); setPicked(undefined); setRect(next); };
  const use = (what: RegionPick) => { void acting.run("use", () => onSelect(what)); };
  const take = (chosen: CaptureTarget) => {
    if (!chosen.rect || chosen.unavailable) return;
    const area = within(chosen.rect, desktop);
    acting.clear();
    setPicked(chosen.id);
    setRect(area);
    if (confirm === "release") use(pickOf(area, chosen));
  };
  const turn = (next: RegionMode) => { frame(null); setMode(next); };

  const pointOf = (event: PointerEvent<HTMLElement>): Point => {
    const box = stage.node.current?.getBoundingClientRect();
    if (!box || !scale) return { x: 0, y: 0 };
    return { x: clamp((event.clientX - box.left) / scale, 0, desktop.width), y: clamp((event.clientY - box.top) / scale, 0, desktop.height) };
  };
  const drag = useDrag<{ from: Point; rect: Rect | null; handle?: CropHandle }>({
    start: (event) => {
      if (acting.busy || !scale) return null;
      const from = pointOf(event);
      const handle = (event.target as HTMLElement).dataset.handle as CropHandle | undefined;
      if (now !== "region" || !rect) return { from, rect: null };
      return handle ? { from, rect, handle } : { from, rect: contains(rect, from) ? rect : null };
    },
    move: ({ from, rect: start, handle }, dx, dy, event) => {
      if (now !== "region") return;
      setDragging(true);
      if (!start) frame(rectBetween(from, pointOf(event), desktop));
      else frame(within(handle ? resizeCrop(start, handle, dx / scale, dy / scale, desktop, undefined, least) : moveCrop(start, dx / scale, dy / scale, desktop), desktop));
    },
    end: ({ from, rect: start }, { moved, cancelled }, event) => {
      setDragging(false);
      if (cancelled) return;
      if (!moved || now !== "region") {
        const chosen = start ? undefined : targetAt(from, choices);
        if (chosen) take(chosen);
        return;
      }
      if (start) return;
      const area = rectBetween(from, pointOf(event), desktop);
      if (area.width < least || area.height < least) frame(null);
      else if (confirm === "release") use(pickOf(area, undefined));
    },
  });

  const keys = (event: KeyboardEvent<HTMLElement>) => {
    if (isComposing(event) || event.ctrlKey || event.metaKey || acting.busy) return;
    const inStage = event.target === event.currentTarget.querySelector(".du-companion-region-stage");
    if (event.key === "Escape") {
      if (!rect && !onCancel) return;
      if (rect) { frame(null); stage.node.current?.focus({ preventScroll: true }); } else onCancel?.();
    } else if (!inStage) return;
    else if (event.key === "Enter") { if (pick) use(pick); }
    else if (event.key === "Delete" || event.key === "Backspace") frame(null);
    else {
      const arrow = arrows[event.key];
      if (!arrow) return;
      if (now === "region") {
        const by = event.shiftKey ? 10 : 1;
        frame(rect ? nudge(rect, arrow[0] * by, arrow[1] * by, event.altKey, desktop, least) : within(largestCrop(desktop, undefined, 0.5), desktop));
      } else if (open.length > 0) {
        const here = open.findIndex((choice) => choice.id === picked);
        const step = arrow[0] + arrow[1];
        const next = open[here < 0 ? 0 : (here + step + open.length) % open.length]!;
        // 只选中，不直接用，免得按错一下就截走了。
        setPicked(next.id);
        setRect(within(next.rect!, desktop));
      }
    }
    event.preventDefault();
    event.stopPropagation();
  };

  // 工具条贴着框，放不下就移到上面，再放不下就压在框里。
  useLayoutEffect(() => {
    const node = bar.current;
    if (!node || !rect || dragging) return;
    const size = { width: node.offsetWidth, height: node.offsetHeight };
    const view = stage.size;
    const spot = place({ left: rect.x * scale, top: rect.y * scale, width: rect.width * scale, height: rect.height * scale }, size, view, { side: "bottom", gap: 8 });
    node.style.left = `${spot.left}px`;
    node.style.top = `${clamp(spot.top, 8, Math.max(8, view.height - size.height - 8))}px`;
  }, [rect, dragging, scale, stage.size, words, acting.error]);

  const css = (area: Rect): CSSProperties => ({ left: area.x * scale, top: area.y * scale, width: area.width * scale, height: area.height * scale });
  const hole = rect ?? (under?.rect && !under.unavailable ? within(under.rect, desktop) : null);
  const size = rect ? words.region.size(rect.width, rect.height) : "";
  const source = pick?.target?.app?.name ?? pick?.target?.title;
  const said = rect ? [target?.title, size, !target && source && words.region.from(source)].filter(Boolean).join("，") : "";
  const lens = src && now === "region" && at && (dragging || !rect) ? at : null;
  return (
    <div ref={ref} className={cx("du-companion-region", className)} style={style} onKeyDown={keys}>
      <div ref={stage.ref} tabIndex={0} role="application" aria-label={words.region.stage} aria-describedby={hint} aria-busy={acting.busy ? true : undefined}
        className="du-companion-region-stage" data-mode={now} data-dragging={dragging || undefined} style={{ aspectRatio: `${desktop.width} / ${desktop.height}` }}
        {...drag}
        onPointerMove={(event) => { setAt(pointOf(event)); drag.onPointerMove(event); }}
        onPointerLeave={() => setAt(null)}
        onDoubleClick={() => { if (pick) use(pick); }}>
        {src ? <img src={src} alt="" draggable={false} /> : backdrop}
        <div className="du-companion-region-shade" data-clear={hole ? "" : undefined}>
          {hole && <div className="du-companion-region-hole" data-state={rect ? "chosen" : "under"} style={css(hole)} />}
        </div>
        {under && (
          <span className="du-companion-region-name" data-refused={under.unavailable ? "" : undefined} style={{ left: Math.max(0, under.rect!.x * scale), top: Math.max(0, under.rect!.y * scale) }}>
            {under.app && <b>{under.app.name}</b>}{under.unavailable ?? under.title}
          </span>
        )}
        {rect && now === "region" && (
          <div className="du-companion-region-box" style={css(rect)}>
            {handles.map((handle) => <i key={handle} data-handle={handle} aria-hidden="true" />)}
            {dragging && <span className="du-companion-region-size">{size}</span>}
          </div>
        )}
        {lens && (
          <div aria-hidden="true" className="du-companion-region-lens" style={{
            left: lens.x * scale + (lens.x * scale > stage.size.width - LENS - 24 ? -LENS - 18 : 18), top: clamp(lens.y * scale + 18, 0, Math.max(0, stage.size.height - LENS - 26)),
            backgroundImage: `url("${src}")`, backgroundSize: `${desktop.width * ZOOM}px ${desktop.height * ZOOM}px`,
            backgroundPosition: `${LENS / 2 - lens.x * ZOOM}px ${LENS / 2 - lens.y * ZOOM}px`,
          }}><span>{Math.round(lens.x)}, {Math.round(lens.y)}</span></div>
        )}
      </div>
      {modes.length > 1 && !dragging && (
        <div className="du-companion-region-modes">
          <Segmented size="sm" aria-label={words.region.mode} value={now} onChange={turn} options={modes.map((item) => ({ value: item, label: words.region.modes[item] }))} />
        </div>
      )}
      {!rect && !dragging && <p className="du-companion-region-tip">{words.region.tip[now]}</p>}
      {pick && !dragging && (
        <div ref={bar} role="toolbar" aria-label={words.region.stage} className="du-companion-region-bar">
          <span className="du-companion-region-say"><b>{size}</b>{source && <span>{source}</span>}</span>
          {typeof tools === "function" ? tools(pick) : tools}
          <Button size="sm" variant="ghost" onClick={() => { frame(null); stage.node.current?.focus({ preventScroll: true }); }}>{words.region.again}</Button>
          <Button size="sm" variant="solid" icon="check" busy={acting.busy === "use"} onClick={() => use(pick)}>{words.region.use}</Button>
          {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
        </div>
      )}
      <span id={hint} hidden>{now === "region" ? words.region.keys : words.region.pickKeys}</span>
      <span role="status" className="du-foundation-hidden">{dragging ? "" : said}</span>
    </div>
  );
}
