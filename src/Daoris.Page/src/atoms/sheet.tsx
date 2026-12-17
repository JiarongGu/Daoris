import { useLayoutEffect, useRef, type ReactNode } from "react";
import { ui } from "../core/translate.ts";
import "./sheet.css";

export function Splitter({ width, max, resize }: { width: number; max: number; resize: (width: number) => void }) {
  const start = useRef(0);
  const change = (value: number) => resize(Math.min(max, Math.max(280, Math.round(value))));
  return <div role="separator" aria-label={ui("inspect.resize")} tabIndex={0} aria-orientation="vertical"
    aria-valuemin={280} aria-valuenow={width} aria-valuemax={max} className="splitter"
    onPointerDown={event => {
      if (event.button !== 0) return;
      start.current = event.clientX + width;
      event.currentTarget.setPointerCapture(event.pointerId);
    }}
    onPointerMove={event => {
      if (event.currentTarget.hasPointerCapture(event.pointerId)) change(start.current - event.clientX);
    }}
    onKeyDown={event => {
      if (event.nativeEvent.isComposing || event.keyCode === 229) return;
      const value = { ArrowLeft: width + 16, ArrowRight: width - 16, Home: 280, End: max }[event.key];
      if (value !== undefined) { event.preventDefault(); change(value); }
    }} />;
}

export function Sheet({ width, overlay, close, children }: {
  width: number; overlay: boolean; close: () => void; children: ReactNode;
}) {
  const panel = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    panel.current?.querySelector<HTMLElement>('[aria-selected="true"]')?.focus();
  }, []);
  return <>
    {overlay && <div className="sheet-cover" onPointerDown={close} />}
    <aside ref={panel} aria-label={ui("inspect.open")} role={overlay ? "dialog" : undefined}
      aria-modal={overlay || undefined} className={overlay ? "inspector sheet" : "inspector"} style={{ width }}
      onKeyDown={event => {
        if (!overlay || event.key !== "Tab") return;
        const controls = panel.current!.querySelectorAll<HTMLElement>(
          'button:enabled:not([tabindex="-1"]), input:enabled, a[href], select:enabled, [tabindex="0"]');
        const first = controls[0], last = controls[controls.length - 1];
        if (event.target === (event.shiftKey ? first : last)) {
          event.preventDefault();
          (event.shiftKey ? last : first)?.focus();
        }
      }}>{children}</aside>
  </>;
}
