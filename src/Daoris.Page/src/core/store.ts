import type { ContextReply, OpenReply, OpenRequest, Refusal, Row, WindowChange, WindowStatus } from "../gen/views.ts";

export type Screen = {
  rows: ReadonlyMap<string, Row>;
  place: string;
  status?: WindowStatus;
  refusal?: Refusal;
};

export const unavailable = { words: { key: "views.unavailable" } };

/// The receiving end of OPEN and CHANGE. Keep the last complete picture on screen
/// while a new tail loads. Record positions version rows, not deliveries.
export class Store {
  private screen: Screen = { rows: new Map(), place: "" };
  private listeners = new Set<() => void>();
  private request: OpenRequest = { place: "home" };
  private generation = 0;
  private opening = false;
  private early: WindowChange[] = [];
  private removed = new Map<string, number>();
  private seq = 0;
  private pending = false;
  private ask: (request: OpenRequest) => Promise<OpenReply>;
  private schedule: (paint: () => void) => void;
  readonly context: (session: string) => Promise<ContextReply>;

  constructor(ask: Store["ask"], schedule: Store["schedule"], context: Store["context"]) {
    this.ask = ask;
    this.schedule = schedule;
    this.context = context;
  }

  read = () => this.screen;
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  private show(values: Partial<Screen>) {
    this.screen = { ...this.screen, ...values };
    if (this.pending) return;
    this.pending = true;
    const schedule = this.schedule;
    schedule(() => {
      this.pending = false;
      this.listeners.forEach(listener => listener());
    });
  }

  status(next: WindowStatus) {
    const prior = this.screen.status;
    if (prior && next.revision <= prior.revision) return;
    this.show({ status: next });
    if (!prior || next.stream !== prior.stream || prior.ready !== next.ready) {
      this.generation++;
      this.early = [];
      this.opening = false;
      if (next.ready) void this.open(this.request);
    }
  }

  more = () => this.open({ ...this.request, tail: (this.request.tail ?? 50) + 50 });

  async open(request: OpenRequest) {
    this.request = request;
    const mine = ++this.generation;
    this.opening = true;
    try {
      const { status, snapshot, refusal } = await this.ask(request);
      if (mine !== this.generation) return;
      this.opening = false;
      const current = this.screen.status;
      const latest = current && current.revision > status.revision ? current : status;
      if (!snapshot) {
        this.show({ status: latest, refusal });
        return;
      }
      this.seq = snapshot.seq;
      this.removed.clear();
      const rows = new Map(snapshot.rows.map(r => [r.id, r]));
      this.show({ place: snapshot.place, rows, status: latest, refusal: undefined });
      for (const event of this.early.splice(0).sort((a, b) => a.change.seq - b.change.seq))
        this.receive(event);
    } catch {
      if (mine !== this.generation) return;
      this.opening = false;
      this.show({ refusal: unavailable });
    }
  }

  receive(event: WindowChange) {
    const { stream, change } = event;
    if (this.opening) { this.early.push(event); return; }
    if (!this.screen.status?.ready || stream !== this.screen.status.stream || change.seq <= this.seq) return;
    if (change.seq !== this.seq + 1) { void this.open(this.request); return; }
    this.seq = change.seq;
    const rows = new Map(this.screen.rows);
    const version = (id: string) => rows.get(id)?.version ?? this.removed.get(id) ?? -1;
    for (const row of change.upsert) {
      if (row.version <= version(row.id)) continue;
      this.removed.delete(row.id);
      rows.set(row.id, row);
    }
    for (const gone of change.remove) {
      if (gone.version <= version(gone.id)) continue;
      rows.delete(gone.id);
      this.removed.set(gone.id, gone.version);
    }
    this.show({ rows });
  }
}
