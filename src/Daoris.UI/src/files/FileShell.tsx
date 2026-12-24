import { useEffect, useId, useRef } from "react";
import type { CSSProperties, PointerEvent as ReactPointerEvent, ReactNode } from "react";
import "./base.css";
import "./navigate.css";
import { cx, useControlled } from "./hooks.ts";

export interface FileShellProps {
  /** 左侧：目录树、常用位置。 */
  sidebar?: ReactNode;
  sidebarOpen?: boolean;
  sidebarWidth?: number;
  onSidebarWidthChange?: (width: number) => void;
  /** 顶上：路径和工具条。 */
  header?: ReactNode;
  children: ReactNode;
  /** 右侧：明细。 */
  inspector?: ReactNode;
  inspectorOpen?: boolean;
  inspectorWidth?: number;
  onInspectorWidthChange?: (width: number) => void;
  /** 底下：状态或传输。 */
  footer?: ReactNode;
  /** 窄的时候两侧浮在上面，点外面会发这个。 */
  onDismissSides?: () => void;
  className?: string;
  style?: CSSProperties;
}

/** 文件管理的骨架：两侧可拉宽。容器窄于 720 像素时，两侧改为浮在内容上。 */
export function FileShell(props: FileShellProps) {
  const { sidebar, sidebarOpen = true, header, children, inspector, inspectorOpen = true, footer, onDismissSides, className, style } = props;
  const [left, setLeft] = useControlled(props.sidebarWidth, 220, props.onSidebarWidthChange);
  const [right, setRight] = useControlled(props.inspectorWidth, 280, props.onInspectorWidthChange);
  const floating = (sidebar && sidebarOpen) || (inspector && inspectorOpen);
  return (
    <div className={cx("du-files-root du-files-shell", className)} style={style}>
      <div className="du-files-shell-body" style={{ "--du-files-left": `${left}px`, "--du-files-right": `${right}px` } as CSSProperties}>
        {sidebar && sidebarOpen && (
          <aside className="du-files-shell-side" data-side="left" aria-label="位置">
            <div className="du-files-shell-scroll">{sidebar}</div>
            <Edge label="左侧宽度" value={left} min={160} max={380} grow={1} onChange={setLeft} />
          </aside>
        )}
        <div className="du-files-shell-main">
          {header && <div className="du-files-shell-header">{header}</div>}
          <div className="du-files-shell-content">{children}</div>
        </div>
        {inspector && inspectorOpen && (
          <aside className="du-files-shell-side" data-side="right" aria-label="明细">
            <div className="du-files-shell-scroll">{inspector}</div>
            <Edge label="右侧宽度" value={right} min={220} max={440} grow={-1} onChange={setRight} />
          </aside>
        )}
        {floating && onDismissSides && <button type="button" tabIndex={-1} className="du-files-shell-scrim" aria-label="收起两侧" onClick={onDismissSides} />}
      </div>
      {footer && <div className="du-files-shell-footer">{footer}</div>}
    </div>
  );
}

function Edge({ label, value, min, max, grow, onChange }: { label: string; value: number; min: number; max: number; grow: 1 | -1; onChange: (value: number) => void }) {
  const id = useId();
  const stop = useRef<(() => void) | null>(null);
  useEffect(() => () => stop.current?.(), []);
  const clamp = (next: number) => Math.round(Math.max(min, Math.min(max, next)));
  const start = (event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.button !== 0) return;
    event.preventDefault();
    const edge = event.currentTarget;
    const from = event.clientX;
    edge.setPointerCapture(event.pointerId);
    edge.dataset.active = "true";
    const move = (moved: PointerEvent) => onChange(clamp(value + (moved.clientX - from) * grow));
    const end = () => {
      delete edge.dataset.active;
      edge.removeEventListener("pointermove", move);
      edge.removeEventListener("pointerup", end);
      edge.removeEventListener("pointercancel", end);
      stop.current = null;
    };
    stop.current = end;
    edge.addEventListener("pointermove", move);
    edge.addEventListener("pointerup", end);
    edge.addEventListener("pointercancel", end);
  };
  return (
    <div
      id={id}
      role="separator"
      aria-orientation="vertical"
      aria-label={label}
      aria-valuenow={value}
      aria-valuemin={min}
      aria-valuemax={max}
      tabIndex={0}
      className="du-files-shell-edge"
      onPointerDown={start}
      onKeyDown={(event) => {
        const step = event.key === "ArrowRight" ? 16 : event.key === "ArrowLeft" ? -16 : 0;
        if (step === 0) return;
        event.preventDefault();
        onChange(clamp(value + step * grow));
      }}
    />
  );
}
