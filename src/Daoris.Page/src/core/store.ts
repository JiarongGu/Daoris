import { Actions, type Invoke, unavailable } from "./press.ts";
import { taskActions } from "./tasks.ts";
import { settingsEditor } from "./settings.ts";
import type { ContextReply, OpenReply, OpenRequest, Refusal, Row, SettingsView, WindowChange, WindowStatus } from "../gen/views.ts";

export type Screen = {
  rows: ReadonlyMap<string, Row>;
  place: string;
  status?: WindowStatus;
  refusal?: Refusal;
  settings?: SettingsView;
};

type Anchor = (open: () => Promise<boolean>) => Promise<boolean>;
export type Pane = { tab: "file" | "changes" | "plan" | "artifacts" | "preview" | "terminal"; path?: string; line?: number;
  observation?: number; committed?: boolean };
export type Reading = { row?: string; top?: number; tail?: number; pane?: Pane };

/// The receiving end of OPEN and CHANGE. Keep the last complete picture on screen
/// while a new tail loads. Record positions version rows, not deliveries.
export class Store {
  private screen: Screen = { rows: new Map(), place: "" };
  private listeners = new Set<() => void>();
  private request: OpenRequest = { place: "home" };
  private generation = 0;
  private early?: WindowChange[];
  private removed = new Map<string, number>();
  private installed?: { stream: number; seq: number };
  private tail?: number;
  private pending = false;
  private ask: (request: OpenRequest) => Promise<OpenReply>;
  private schedule: (paint: () => void) => void;
  readonly context: (session: string) => Promise<ContextReply>;
  readonly actions: Actions;
  readonly tasks: ReturnType<typeof taskActions>;
  readonly editor: ReturnType<typeof settingsEditor>;
  private readings = new Map<string, Reading>();
  async visitTask(key: string) {
    if (await this.open({ place: "home" })) this.actions.edit("board", { text: "", key });
  }
  pane() { return this.reading(this.screen.place).pane; }
  choosePane(pane?: Pane) {
    this.reading(this.screen.place).pane = pane;
    this.show({});
  }
  reading(place: string) {
    if (!this.readings.has(place)) this.readings.set(place, {});
    return this.readings.get(place)!;
  }

  constructor(ask: Store["ask"], schedule: Store["schedule"], context: Store["context"],
    invoke: Invoke = async () => ({ refusal: unavailable, retryable: false }),
    apply?: (general: SettingsView["general"]) => void) {
    this.ask = ask;
    this.schedule = schedule;
    this.context = context;
    this.actions = new Actions(invoke, () => this.visitStarted(), () => {
      // Local edits are visible immediately, even while a watch paint is queued.
      this.screen = { ...this.screen };
      this.notify();
    });
    this.tasks = taskActions(this.actions);
    this.editor = settingsEditor(this.actions, this.read, settings => {
      this.settingsStream = this.screen.status?.stream;
      apply?.(settings.general);
      this.show({ settings });
    });
  }

  private settingsStream?: number;

  private visitStarted() {
    if (this.request.place !== "home") return;
    const place = this.actions.takeDestination(this.screen.rows);
    if (place) void this.open({ place });
  }

  read = () => this.screen;
  receipts() {
    // A late acknowledgement advances the row version, keeping the original ending in order.
    return [...this.screen.rows.values()].filter(row => row.receipt)
      .sort((a, b) => b.evidence.seq - a.evidence.seq).map(row => row.receipt!);
  }
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  private notify() {
    this.listeners.forEach(listener => listener());
  }

  private show(values: Partial<Screen>) {
    const refresh = values.rows?.has("settings") &&
      (values.rows.get("settings")!.version !== this.screen.rows.get("settings")?.version ||
        values.status && values.status.stream !== this.settingsStream);
    this.actions.reconcile(values.rows, values.status?.asks);
    this.screen = { ...this.screen, ...values };
    if (refresh) void this.editor.inspect();
    if (values.rows) this.visitStarted();
    if (this.pending) return;
    this.pending = true;
    const schedule = this.schedule;
    schedule(() => {
      this.pending = false;
      this.notify();
    });
  }

  status(next: WindowStatus) {
    const prior = this.screen.status;
    if (prior && next.revision <= prior.revision) return;
    this.show({ status: next });
    if (!prior || next.stream !== prior.stream || prior.ready !== next.ready) {
      this.generation++;
      this.installed = undefined;
      this.early = undefined;
      if (next.ready) void this.retry();
    }
  }

  private anchor?: Anchor;
  // Only a delivered OPEN moves the cursor. Reloads and reading older rows stay on this visit.
  private trail: string[] = [];
  private cursor = -1;
  private destination?: number;
  canTravel(step: -1 | 1) { return this.trail[this.cursor + step] !== undefined; }
  travel(step: -1 | 1) {
    const destination = this.cursor + step;
    const place = this.trail[destination];
    return place ? this.open({ place }, undefined, destination) : Promise.resolve(false);
  }

  retry = () => this.open(this.request, this.anchor, this.destination);
  more = (anchor?: Anchor) => this.open({ place: this.screen.place, tail: (this.tail ?? 50) + 50 }, anchor);
  dependencyPage = (id: string, page: number) =>
    this.open({ place: "home", pages: { ...this.request.pages, [id]: page } });

  open(request: OpenRequest, anchor?: Anchor, destination?: number) {
    if (request.place !== "home") this.actions.leaveHome();
    const reading = this.readings.get(request.place);
    if (reading?.tail && !request.tail) request = { ...request, tail: reading.tail };
    if (reading?.row) request = { ...request, anchor: reading.row };
    this.request = request;
    this.anchor = anchor;
    this.destination = destination;
    if (this.screen.refusal) this.show({ refusal: undefined });
    const load = () => this.load(request);
    return anchor ? anchor(load) : load();
  }

  private async load(request: OpenRequest) {
    const mine = ++this.generation;
    // The server may have accepted an OPEN even when its reply is lost. The
    // frozen picture is safe to read, but cannot be the base of another delta.
    this.installed = undefined;
    const early: WindowChange[] = [];
    this.early = early;
    try {
      const { status, snapshot, refusal } = await this.ask(request);
      if (mine !== this.generation) return false;
      this.early = undefined;
      const current = this.screen.status;
      const latest = current && current.revision > status.revision ? current : status;
      if (!snapshot || status.stream !== latest.stream || !latest.ready) {
        this.show({ status: latest, refusal: refusal ?? unavailable });
        return false;
      }
      this.installed = { stream: status.stream, seq: snapshot.seq };
      if (request.place === "workspace") this.request = { place: snapshot.place };
      this.tail = request.tail;
      this.anchor = undefined;
      this.removed.clear();
      const rows = new Map(snapshot.rows.map(r => [r.id, r]));
      if (request.anchor || request.tail) {
        const history = rows.get("place/" + snapshot.place)?.children ?? [];
        const omitted = history.length && rows.get(history[0]!)?.kind === "earlier" ? 1 : 0;
        this.tail = this.reading(snapshot.place).tail = Math.max(request.tail ?? 50, history.length - omitted);
      }
      if (this.destination !== undefined && this.trail[this.destination] === snapshot.place)
        this.cursor = this.destination;
      else if (this.trail[this.cursor] !== snapshot.place)
        this.trail.splice(++this.cursor, Infinity, snapshot.place);
      this.destination = undefined;
      // An explicit visit can win the race with workspace before any place has painted.
      const moved = request.place !== "workspace" && this.screen.place !== snapshot.place;
      this.show({ place: snapshot.place, rows, status: latest, refusal: undefined });
      if (moved && rows.has("sessions")) void this.actions.run(snapshot.place, snapshot.seq, "select");
      for (const event of early.sort((a, b) => a.change.seq - b.change.seq))
        this.receive(event);
      return true;
    } catch {
      if (mine !== this.generation) return false;
      this.early = undefined;
      this.installed = undefined;
      this.show({ refusal: unavailable });
      return false;
    }
  }

  receive(event: WindowChange) {
    const { stream, change } = event;
    if (this.early) { this.early.push(event); return; }
    const base = this.installed;
    if (!base || stream !== base.stream || change.seq <= base.seq) return;
    if (change.seq !== base.seq + 1) { void this.retry(); return; }
    base.seq = change.seq;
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
