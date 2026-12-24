import { useEffect, useMemo, useRef, useState, type DependencyList } from "react";

// A replacement hides the old answer immediately. Revalidating the same page
// keeps the last reading visible while we wait. With `wait` a question that
// keeps changing is asked once, when it has been still for so long.
export function useQuery<T>(read: () => Promise<T> | undefined, inputs: DependencyList,
  { revalidate, wait }: { revalidate?: unknown; wait?: number } = {}) {
  const key = useMemo(() => ({}), inputs);
  const [result, show] = useState<{ key: object; value: T }>();
  const asked = useRef<object>(undefined);
  useEffect(() => {
    let active = true, timer: number | undefined;
    async function run() {
      asked.current = key;
      const pending = read();
      if (!pending) return;
      const value = await pending;
      if (!active) return;
      show({ key, value });
    }
    if (wait && asked.current === key) timer = window.setTimeout(run, wait);
    else void run();
    return () => { active = false; window.clearTimeout(timer); };
  }, [key, revalidate, wait]);
  return result?.key === key ? result.value : undefined;
}
