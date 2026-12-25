import { useEffect, useState } from "react";
import type { ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { useLatest } from "./hooks.ts";
import "../styles/base.css";

export function LiveRegion({ message }: { message: string }) {
  return <div className="du-foundation-hidden" role="status" aria-live="polite" aria-atomic="true">{message}</div>;
}

export interface UndoBarProps {
  children: ReactNode;
  onUndo: () => void;
  onExpire: () => void;
  /** 停留毫秒数；指针或焦点停在上面时不计时。 */
  duration?: number;
}

export function UndoBar({ children, onUndo, onExpire, duration = 7000 }: UndoBarProps) {
  const [held, setHeld] = useState(false);
  const expire = useLatest(onExpire);
  useEffect(() => {
    if (held) return;
    const timer = window.setTimeout(() => expire.current(), duration);
    return () => window.clearTimeout(timer);
  }, [held, duration, expire]);
  return (
    <div
      className="du-workspace-undo"
      role="status"
      onPointerEnter={() => setHeld(true)}
      onPointerLeave={() => setHeld(false)}
      onFocus={() => setHeld(true)}
      onBlur={() => setHeld(false)}
    >
      <span className="du-workspace-notice-text">{children}</span>
      <Button size="sm" variant="ghost" tone="accent" onClick={onUndo}>撤销</Button>
      <IconButton size="xs" icon="close" label="关闭提示" onClick={onExpire} />
    </div>
  );
}

