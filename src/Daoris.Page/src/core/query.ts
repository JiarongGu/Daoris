import { useEffect, useMemo, useState, type DependencyList } from "react";

// A replacement hides the old answer immediately. Revalidating the same page
// or polling after a reply keeps the last reading visible while we wait.
export function useQuery<T>(read: () => Promise<T> | undefined, inputs: DependencyList,
  { revalidate, poll }: { revalidate?: unknown; poll?: number } = {}) {
  const key = useMemo(() => ({}), inputs);
  const [result, show] = useState<{ key: object; value: T }>();
  useEffect(() => {
    let active = true, timer: number | undefined;
    async function run() {
      const pending = read();
      if (!pending) return;
      const value = await pending;
      if (!active) return;
      show({ key, value });
      if (poll) timer = window.setTimeout(run, poll);
    }
    void run();
    return () => { active = false; window.clearTimeout(timer); };
  }, [key, revalidate, poll]);
  return result?.key === key ? result.value : undefined;
}
