import {
  useEffect, useLayoutEffect, useRef, useState, type HTMLAttributes, type ReactNode,
} from "react";
import { createPortal } from "react-dom";
import { cx, isComposing, useLatest, type Align, type Side } from "./foundation.ts";
import { useFloat, type FloatClose } from "../../foundation/float.ts";
import type { Rect } from "../types.ts";
import "./overlay.css";

/* 浮层不留在原处：原处的样式会漏进来，列表里也放不下一个 div。挪到最近的主题范围或对话框里，颜色和可点性都不变。 */
function Portal({ children }: { children: ReactNode }) {
  const marker = useRef<HTMLSpanElement>(null);
  const [home, setHome] = useState<Element>();
  useLayoutEffect(() => {
    const near = marker.current?.closest("dialog, [data-theme]");
    setHome(near && near !== document.documentElement ? near : document.body);
  }, []);
  return home ? createPortal(children, home) : <span ref={marker} hidden />;
}

export type Anchor = Element | Rect | { x: number; y: number };

export interface FloatingProps extends Omit<HTMLAttributes<HTMLDivElement>, "role"> {
  anchor: () => Anchor | null | undefined;
  side?: Side | undefined;
  align?: Align | undefined;
  gap?: number | undefined;
  /** 打开后焦点去哪里。none 留在原处，适合跟着选区出现的工具条。 */
  focus?: "first" | "panel" | "none" | undefined;
  onClose: (reason: FloatClose) => void;
  role?: "dialog" | "toolbar" | undefined;
  label: string;
}

/** 贴着锚点、浮在最上面的一块。挂上就打开，卸下就关闭，焦点还给原来的地方。 */
export function Floating(props: FloatingProps) {
  return <Portal><OpenFloating {...props} /></Portal>;
}

function OpenFloating({ anchor, side, align, gap, focus = "panel", onClose, role = "dialog", label, className, children, ...rest }: FloatingProps) {
  const float = useFloat({ anchor, side, align, gap, onClose, focus: focus === "first" ? undefined : focus === "panel" ? (node) => node : "none", sealed: true });
  return (
    <div {...rest} {...float} role={role} aria-label={label} className={cx(float.className, "du-artifacts-floating", className)} onKeyDown={(event) => { rest.onKeyDown?.(event); float.onKeyDown(event); }}>
      {children}
    </div>
  );
}

/** 页面级快捷键。输入法选字时不响应；焦点在输入框里时，只响应带修饰键的。 */
export function useKeys(active: boolean, onKey: (event: globalThis.KeyboardEvent) => void) {
  const latest = useLatest(onKey);
  useEffect(() => {
    if (!active) return;
    const listen = (event: globalThis.KeyboardEvent) => { if (!event.defaultPrevented && !isComposing(event)) latest(event); };
    document.addEventListener("keydown", listen);
    return () => document.removeEventListener("keydown", listen);
  }, [active, latest]);
}

export { isTyping } from "../../foundation/focus.ts";
