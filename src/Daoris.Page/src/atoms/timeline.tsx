import { useLayoutEffect, useRef, type ReactNode } from "react";
import "./timeline.css";

export function Timeline({ label, items }: { label: string; items: { key: number; body: ReactNode }[] }) {
  return <ol className="timeline" aria-label={label}>
    {items.map(item => <li key={item.key}>{item.body}</li>)}
  </ol>;
}

export function Output({ label, text, follow = false }: { label: string; text: string; follow?: boolean }) {
  const region = useRef<HTMLPreElement>(null);
  const atEnd = useRef(true);
  useLayoutEffect(() => {
    const area = region.current!;
    if (follow && atEnd.current) area.scrollTop = area.scrollHeight;
  }, [text, follow]);
  return <pre className="output" role="region" aria-label={label} tabIndex={0} ref={region}
    onScroll={event => {
      const area = event.currentTarget;
      atEnd.current = area.scrollHeight - area.scrollTop - area.clientHeight < 2;
    }}>{text}</pre>;
}
