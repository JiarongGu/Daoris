import { useEffect, useRef } from "react";
import "./well.css";

/// Mono text as written that scrolls inside its own box; `follow` keeps its end in view (an agent's last lines), else it opens at its start (a file's text).
export function Well({ children, follow = false }: { children: string; follow?: boolean }) {
  const box = useRef<HTMLPreElement>(null);
  useEffect(() => { if (follow && box.current) box.current.scrollTop = box.current.scrollHeight; }, [children, follow]);
  return <pre className="well" ref={box}>{children}</pre>;
}
