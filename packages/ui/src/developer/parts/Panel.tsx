/** 靠着按钮打开的小面板，里面可以放表单。Esc 或点外面关上，焦点还给按钮。 */
import { useCallback, useState, type ReactNode } from "react";
import { useFloat } from "../../foundation/float.ts";
import { cx } from "../../foundation/utils.ts";
import "../styles/base.css";

export function Panel({ anchor, label, onClose, children, className }: {
  anchor: HTMLElement; label: string; onClose: () => void; children: ReactNode; className?: string;
}) {
  // 里面的表单先用 Escape。
  const float = useFloat({ anchor: () => anchor, align: "end", gap: 4, onClose, focus: (node) => node.querySelector<HTMLElement>("[data-autofocus]"), yields: true, sealed: true });
  return <div {...float} className={cx(float.className, "du-developer-panel", className)} role="dialog" aria-label={label}>{children}</div>;
}

/** 面板开着没有，靠谁开。 */
export function usePanel(): { anchor: HTMLElement | null; toggle: (node: HTMLElement) => void; close: () => void } {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const toggle = useCallback((node: HTMLElement) => setAnchor((before) => before ? null : node), []);
  const close = useCallback(() => setAnchor(null), []);
  return { anchor, toggle, close };
}
