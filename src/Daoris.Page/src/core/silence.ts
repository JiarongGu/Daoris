/// Whether the host is answering, as the page can tell: the page asks and is told, and a host that stops answering shows only as requests that wait. Pure over a clock the caller
/// gives, so nothing here waits.
export type Hearing = { silent: false } | { silent: true; lastHeard: number | undefined };

/// A host is silent when a request has waited past `limit` and nothing at all (an answer, an event) has been heard from it for as long: a host that is slow to answer one
/// request but still speaks is not silent. `lastHeard` is when it last spoke, which the page says beside what it still shows.
export class Silence {
  private lastHeard: number | undefined;
  private readonly pending = new Map<number, number>();

  private readonly limit: number;

  constructor(limit: number) {
    this.limit = limit;
  }

  /// The host said something unasked: an event.
  heard(now: number): void {
    this.lastHeard = now;
  }

  asked(id: number, now: number): void {
    this.pending.set(id, now);
  }

  /// The host answered a request, by its result or its refusal.
  answered(id: number, now: number): void {
    this.pending.delete(id);
    this.lastHeard = now;
  }

  /// The bridge gave up on a request (its timeout): it no longer waits, so it no longer makes the host silent; the next beat asks again.
  gaveUp(id: number): void {
    this.pending.delete(id);
  }

  state(now: number): Hearing {
    const waited = this.pending.size > 0 && now - Math.min(...this.pending.values()) >= this.limit;
    const quiet = this.lastHeard === undefined || now - this.lastHeard >= this.limit;
    return waited && quiet ? { silent: true, lastHeard: this.lastHeard } : { silent: false };
  }
}

/// What a page's fault says, on one line: an error's message, a thrown string as it is, nothing of anything else.
export function stoppedMessage(fault: unknown): string {
  const text = fault instanceof Error ? fault.message : typeof fault === "string" ? fault : "";
  return text.split("\n")[0]?.trim() ?? "";
}
