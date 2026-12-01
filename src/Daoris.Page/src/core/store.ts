import type { Row } from "../gen/contract.ts";

type Listener = () => void;

/// The rows the host has sent, by id. A row is replaced only by a higher version; whoever draws a row hears of that row alone.
export class Store {
  place = "";
  seq = 0;
  private rows = new Map<string, Row>();
  private listeners = new Map<string, Set<Listener>>();

  row(id: string): Row | undefined {
    return this.rows.get(id);
  }

  /// A place whole: every row the page holds is replaced, and every listener is told.
  snapshot(place: string, seq: number, rows: Row[]): void {
    this.place = place;
    this.seq = seq;
    const before = new Set([...this.rows.keys(), ...rows.map((r) => r.id)]);
    this.rows = new Map(rows.map((r) => [r.id, r]));
    for (const id of before) this.tell(id);
  }

  /// A change; false when `seq` skips one, which the caller answers by asking for the place again. One the snapshot already holds is ignored.
  change(seq: number, upsert: Row[], remove: { id: string; version: number }[]): boolean {
    if (seq <= this.seq) return true;
    if (seq !== this.seq + 1) return false;
    this.seq = seq;
    for (const row of upsert) {
      const had = this.rows.get(row.id);
      if (had && had.version >= row.version) continue;
      this.rows.set(row.id, row);
      this.tell(row.id);
    }
    for (const gone of remove) {
      const had = this.rows.get(gone.id);
      if (!had || had.version >= gone.version) continue;
      this.rows.delete(gone.id);
      this.tell(gone.id);
    }
    return true;
  }

  /// Calls `listener` when the row changes, snapshot or change; returns the way to stop.
  subscribe(id: string, listener: Listener): () => void {
    const set = this.listeners.get(id) ?? new Set<Listener>();
    set.add(listener);
    this.listeners.set(id, set);
    return () => set.delete(listener);
  }

  private tell(id: string): void {
    for (const listener of [...(this.listeners.get(id) ?? [])]) listener();
  }
}
