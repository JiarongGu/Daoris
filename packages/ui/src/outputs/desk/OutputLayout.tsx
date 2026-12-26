/*
  把对话和产出摆在一起。旁边、浮起、收起只换样子，面板里的东西从头到尾是同一份，
  所以换来换去，读到哪里、滚到哪里都不丢。
*/
import { useEffect, useLayoutEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { useControlled, useWidth, useMergedRef } from "../../foundation/hooks.ts";
import { clamp, type RootProps, cx } from "../../foundation/utils.ts";
import { ResizeEdge } from "../../navigation/layout/ResizeEdge";
import type { MenuEntryList } from "../../navigation/overlay/Menu";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import { useWords } from "../words.ts";
import { OutputDesk } from "./OutputDesk.tsx";
import { OutputStrip } from "./Strip.tsx";
import "../styles/parts.css";
import { beginDrag } from "../../foundation/drag.ts";
import "../styles/desk.css";

const ROOM = 380, LIST = 360;

export interface OutputLayoutProps extends RootProps {
  /** 对话。 */
  children: ReactNode;
  /** 看一项时面板的宽度，像素。只列清单时窄得多，另由人拖。 */
  width?: number;
  defaultWidth?: number;
  minWidth?: number;
  maxWidth?: number;
  onWidthChange?: (width: number) => void;
  /** 整块比这还窄时，面板盖在对话上。 */
  narrowAt?: number;
  empty?: ReactNode;
}

export function OutputLayout({ children, width: held, defaultWidth = 520, minWidth = 340, maxWidth = 1100, onWidthChange, narrowAt = 820, empty, className, style, ref }: OutputLayoutProps) {
  const words = useWords();
  const { over: overlaid } = useOutputParts();
  const { view: { placement }, current, shown, place, session } = useOutputs();
  const root = useRef<HTMLDivElement>(null), panel = useRef<HTMLElement>(null);
  const outer = useMergedRef(root, ref);
  const room = useWidth(root);
  const narrow = room > 0 && room < narrowAt;
  const [wanted, setWanted] = useControlled(held, defaultWidth, onWidthChange);
  const most = Math.max(minWidth, Math.min(maxWidth, room - ROOM));
  // 清单只有名字，窄一些就够，宽处留给对话；打开一项才要阅读的宽度。两边各记各的。
  const [listed, setListed] = useState(LIST);
  const reading = !!current, side = clamp(reading ? wanted : listed, minWidth, most);
  const over = narrow && placement === "side";
  useLayoutEffect(() => { overlaid.current = over; }, [overlaid, over]);

  // 浮窗的位置按空余的几分之几记，窗口变大变小都还在里面。
  const [spot, setSpot] = useState({ x: 1, y: 0.12 });
  const from = useRef(spot);
  const slack = () => {
    const outer = root.current, inner = panel.current;
    return { x: Math.max(1, (outer?.clientWidth ?? 0) - (inner?.offsetWidth ?? 0) - 24), y: Math.max(1, (outer?.clientHeight ?? 0) - (inner?.offsetHeight ?? 0) - 24) };
  };
  const shift = (dx: number, dy: number) => { const free = slack(); setSpot({ x: clamp(from.current.x + dx / free.x, 0, 1), y: clamp(from.current.y + dy / free.y, 0, 1) }); };
  const nudge = (event: KeyboardEvent) => {
    const step = event.shiftKey ? 64 : 16;
    const by = { ArrowLeft: [-step, 0], ArrowRight: [step, 0], ArrowUp: [0, -step], ArrowDown: [0, step] }[event.key];
    if (!by) return;
    event.preventDefault();
    event.stopPropagation();
    from.current = spot;
    shift(by[0]!, by[1]!);
  };

  // 盖在上面、或者用键盘打开的，焦点跟进去；关上时还给原来的地方。鼠标点开的不抢焦点。
  const opener = useRef<HTMLElement | null>(null);
  useLayoutEffect(() => {
    const at = document.activeElement;
    const outside = at instanceof HTMLElement && at !== document.body && !panel.current?.contains(at) ? at : null;
    if (!shown) return;
    if (outside) opener.current = outside;
    if (over || outside?.matches(":focus-visible")) (panel.current?.querySelector<HTMLElement>("[data-outputs-pane]:not([inert]) > article") ?? panel.current)?.focus({ preventScroll: true });
    const own = panel.current;
    return () => { if (own?.contains(document.activeElement) || document.activeElement === document.body) requestAnimationFrame(() => { if (opener.current?.isConnected && document.activeElement === document.body) opener.current.focus({ preventScroll: true }); }); };
  }, [shown, over]);
  useEffect(() => { opener.current = null; }, [session]);

  const floating = placement === "float";
  const extras = <span className="du-outputs-acts">
    {floating && !narrow && <IconButton size="sm" icon="drag" label={words.move} className="du-outputs-grip" onKeyDown={nudge}
      onPointerDown={(event) => { from.current = spot; beginDrag(event, { threshold: 2, cursor: "move", onMove: ({ dx, dy }) => shift(dx, dy), onEnd: (kept) => { if (!kept) setSpot(from.current); } }); }} />}
    <IconButton size="sm" icon="close" label={words.close} onClick={() => place("closed")} />
  </span>;
  const arrange: MenuEntryList = [
    { id: "float", label: floating ? words.dock : words.float, icon: floating ? "panelRight" : "layers", onSelect: () => place(floating ? "side" : "float") },
    { id: "tuck", label: words.tuck, icon: "minus", onSelect: () => place("tucked") },
  ];

  return (
    <div ref={outer} className={cx("du-outputs-layout", className)} data-place={placement} data-narrow={narrow || undefined} data-reading={reading || undefined} style={{ "--_side": `${side}px`, "--_x": spot.x, "--_y": spot.y, ...style } as CSSProperties}>
      <div className="du-outputs-main" inert={over}>{children}</div>
      {over && <button type="button" className="du-outputs-scrim" tabIndex={-1} aria-label={words.scrim} onClick={() => place("tucked")} />}
      {placement !== "closed" && (
        <section ref={panel} className="du-outputs-panel" tabIndex={-1} aria-label={words.panel} inert={!shown}>
          {placement === "side" && !narrow && <ResizeEdge className="du-outputs-edge" label={words.resize} upright way={-1} value={side} min={minWidth} max={most} onChange={reading ? setWanted : setListed} onReset={() => { if (reading) setWanted(defaultWidth); else setListed(LIST); }} />}
          <OutputDesk tight={floating} end={extras} arrange={arrange} empty={empty} onLeave={() => place(floating || narrow ? "tucked" : "closed")} />
        </section>
      )}
      {placement === "tucked" && <OutputStrip />}
    </div>
  );
}
