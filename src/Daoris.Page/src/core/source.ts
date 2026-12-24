import { useRef, useState } from "react";
import type { CopyPage, PressReply, Refusal } from "../gen/views.ts";

interface Rest { of: CopyPage; text: string; next?: number; loading?: boolean; refusal?: Refusal }

/// A text the window reads a page at a time: everything that has arrived, and the way to ask for the next page. Reading the same first page again
/// keeps what follows it. A different one starts over, and an answer for the old one is dropped.
export function useSource(first: CopyPage | undefined, read: (offset: number, stamp?: string) => Promise<PressReply>) {
  const [held, keep] = useState<Rest>();
  const asked = useRef<{ of: CopyPage; next: number } | undefined>(undefined);
  const mine = held && first && held.of.stamp === first.stamp && held.of.text === first.text ? held : undefined;
  const next = mine ? mine.next : first?.next;
  const refusal = mine?.refusal;
  const more = first?.text === undefined || next == null || refusal ? undefined : () => {
    const of = mine?.of ?? first;
    if (asked.current?.of === of && asked.current.next === next) return;
    asked.current = { of, next };
    keep({ of, text: mine?.text ?? "", next, loading: true });
    void read(next, first.stamp).then(reply => keep(last => last?.of !== of || last.next !== next ? last
      : { of, text: last.text + (reply.page?.text ?? ""), next: reply.page?.next, refusal: reply.refusal }));
  };
  return {
    text: first?.text === undefined ? undefined : first.text + (mine?.text ?? ""),
    more, loading: !!mine?.loading, refusal,
    restart() { asked.current = undefined; keep(undefined); },
  };
}
