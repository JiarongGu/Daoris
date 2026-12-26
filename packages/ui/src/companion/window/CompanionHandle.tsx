import { Counter } from "../../foundation/Status.tsx";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useId, type KeyboardEvent } from "react";
import { clamp, ContextMenu, cx, isComposing, Spinner, useDrag } from "../base.ts";
import type { CompanionStatus, Point, Size } from "../types.ts";
import { TrayIcon } from "../tray/TrayIcon.tsx";
import { useCompanionWords } from "../words.tsx";
import "./window.css";

export type DockEdge = "left" | "right" | "top" | "bottom";

/** 停在屏幕的哪一边，沿着那一边走了多远，0 到 1。 */
export interface DockSpot { edge: DockEdge; offset: number }

/** 离哪一边最近就停到哪一边。at 是把手的中心。 */
export function dockSpot(at: Point, screen: Size): DockSpot {
  const far: Record<DockEdge, number> = { left: at.x, right: screen.width - at.x, top: at.y, bottom: screen.height - at.y };
  const edge = (Object.keys(far) as DockEdge[]).reduce((best, next) => (far[next] < far[best] ? next : best));
  const along = edge === "left" || edge === "right" ? at.y / screen.height : at.x / screen.width;
  return { edge, offset: clamp(Number.isFinite(along) ? along : 0.5, 0, 1) };
}

export interface HandleMove {
  /** 从按下算起一共移动了多少像素，按屏幕坐标。键盘每按一次是一段。 */
  dx: number;
  dy: number;
  phase: "move" | "end";
  via: "pointer" | "keyboard";
}

export interface CompanionHandleProps {
  status?: CompanionStatus;
  /** 有几件在等人。 */
  count?: number;
  /** 收起时贴着哪一边，决定圆角朝哪里。 */
  edge?: DockEdge;
  /** 正有东西拖到上面。 */
  over?: boolean;
  onOpen: () => void;
  /** 移动窗口由宿主做，这里只报告移动了多少。松手时用 dockSpot 算停在哪里。 */
  onMove?: (move: HandleMove) => void;
  /** 右键或 Shift+F10 打开的菜单。 */
  entries?: MenuEntryList;
  className?: string;
}

const arrows: Record<string, [number, number] | undefined> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };

/** 小窗收起后留在屏幕边上的把手。看得到此刻的状态，按下打开，也可以拖走。 */
export function CompanionHandle({ status = "idle", count = 0, edge = "right", over, onOpen, onMove, entries, className }: CompanionHandleProps) {
  const words = useCompanionWords();
  const hint = useId();
  const drag = useDrag<Point>({
    start: (event) => ({ x: event.screenX, y: event.screenY }),
    move: (from, _dx, _dy, event) => onMove?.({ dx: event.screenX - from.x, dy: event.screenY - from.y, phase: "move", via: "pointer" }),
    end: (from, { moved, cancelled }, event) => {
      if (moved) onMove?.({ dx: event.screenX - from.x, dy: event.screenY - from.y, phase: "end", via: "pointer" });
      else if (!cancelled) onOpen();
    },
    slop: 4,
  });
  const keys = (event: KeyboardEvent) => {
    const arrow = arrows[event.key];
    if (!arrow || !onMove || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
    event.preventDefault();
    const by = event.shiftKey ? 80 : 16;
    onMove({ dx: arrow[0] * by, dy: arrow[1] * by, phase: "end", via: "keyboard" });
  };
  const handle = (
    <button type="button" data-edge={edge} data-status={status} data-over={over || undefined} className={cx("du-companion-handle", className)}
      aria-label={[words.handle.open, words.status[status], count > 0 && words.handle.waiting(count)].filter(Boolean).join("，")} {...(onMove ? { "aria-describedby": hint } : {})}
      {...drag} onKeyDown={keys}
      // 指针按下已经在松手时处理，这里只留给键盘和读屏。
      onClick={(event) => { if (event.detail === 0) onOpen(); }}>
      {status === "working" ? <Spinner size="lg" /> : <TrayIcon status={status} size={20} decorative />}
      <Counter aria-hidden="true" strong tone="accent" value={count} className="du-companion-handle-count" />
    </button>
  );
  return (
    <>
      {entries?.length ? <ContextMenu entries={entries} label={words.handle.open}>{handle}</ContextMenu> : handle}
      {onMove && <span id={hint} hidden>{words.handle.move}</span>}
    </>
  );
}
