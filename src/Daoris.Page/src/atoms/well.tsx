import { useEffect, useRef } from "react";
import "./well.css";

/// Mono text that scrolls inside its own box and follows its end (an agent's last lines).
export function Well({ children }: { children: string }) {
  const box = useRef<HTMLPreElement>(null);
  useEffect(() => { if (box.current) box.current.scrollTop = box.current.scrollHeight; }, [children]);
  return <pre className="well" ref={box}>{children}</pre>;
}
