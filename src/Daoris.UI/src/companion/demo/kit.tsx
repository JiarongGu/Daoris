import { useCallback, useEffect, useRef, type ReactNode } from "react";

/** 一块示例：上面说看什么，下面是真的组件。 */
export function Piece({ title, note, wide, children }: { title: string; note?: ReactNode; wide?: boolean; children: ReactNode }) {
  return (
    <section className="du-companion-demo-piece" data-wide={wide || undefined}>
      <header><h3>{title}</h3>{note && <p>{note}</p>}</header>
      <div className="du-companion-demo-stand">{children}</div>
    </section>
  );
}

/** 会随组件一起停下的定时。 */
export function useTimers() {
  const live = useRef(new Set<ReturnType<typeof setTimeout>>());
  useEffect(() => { const timers = live.current; return () => { timers.forEach(clearTimeout); timers.clear(); }; }, []);
  return useCallback((work: () => void, ms: number) => {
    const timer = setTimeout(() => { live.current.delete(timer); work(); }, ms);
    live.current.add(timer);
    return () => { clearTimeout(timer); live.current.delete(timer); };
  }, []);
}
