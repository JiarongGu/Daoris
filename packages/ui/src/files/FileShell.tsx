import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import type { CSSProperties, ReactNode } from "react";
import { ResizeEdge } from "../navigation/layout/ResizeEdge.tsx";
import "./base.css";
import "./navigate.css";
import { cx, useControlled } from "./hooks.ts";

export interface FileShellProps extends RootProps {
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
}

/** 文件管理的骨架：两侧可拉宽。容器窄于 720 像素时，两侧改为浮在内容上。 */
export function FileShell(props: FileShellProps) {
  const w = useFileWords();
  const { sidebar, sidebarOpen = true, header, children, inspector, inspectorOpen = true, footer, onDismissSides, className, style } = props;
  const [left, setLeft] = useControlled(props.sidebarWidth, 220, props.onSidebarWidthChange);
  const [right, setRight] = useControlled(props.inspectorWidth, 280, props.onInspectorWidthChange);
  const floating = (sidebar && sidebarOpen) || (inspector && inspectorOpen);
  return (
    <div ref={props.ref} className={cx("du-files-root du-files-shell", className)} style={style}>
      <div className="du-files-shell-body" style={{ "--du-files-left": `${left}px`, "--du-files-right": `${right}px` } as CSSProperties}>
        {sidebar && sidebarOpen && (
          <aside className="du-files-shell-side" data-side="left" aria-label={w.place}>
            <div className="du-files-shell-scroll">{sidebar}</div>
            <ResizeEdge upright className="du-files-shell-edge" label={w.leftWidth} value={left} min={160} max={380} onChange={setLeft} />
          </aside>
        )}
        <div className="du-files-shell-main">
          {header && <div className="du-files-shell-header">{header}</div>}
          <div className="du-files-shell-content">{children}</div>
        </div>
        {inspector && inspectorOpen && (
          <aside className="du-files-shell-side" data-side="right" aria-label={w.facts}>
            <div className="du-files-shell-scroll">{inspector}</div>
            <ResizeEdge upright className="du-files-shell-edge" label={w.rightWidth} value={right} min={220} max={440} way={-1} onChange={setRight} />
          </aside>
        )}
        {floating && onDismissSides && <button type="button" tabIndex={-1} className="du-files-shell-scrim" aria-label={w.foldSides} onClick={onDismissSides} />}
      </div>
      {footer && <div className="du-files-shell-footer">{footer}</div>}
    </div>
  );
}
