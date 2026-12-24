import { Actions, type Draft, type Invoke, unavailable } from "./press.ts";
import { taskActions } from "./tasks.ts";
import { queueActions } from "./queue.ts";
import { keptPictures, type Pictures } from "./pictures.ts";
import { sectionOf, settingsEditor, type Saves, type Section } from "./settings.ts";
import type { DraftKeeper } from "./drafts.ts";
import { choiceActions, type Picked } from "./choosing.ts";
import { extensionActions } from "./extensions.ts";
import { blank, returnedParts } from "./handing.ts";
import { refreshRoles, settleRoles } from "./opening.ts";
import { placedRoles, type Held } from "./roles.ts";
import { Shelf } from "./files.ts";
import type { Visit } from "./navigation.ts";
import type { Note } from "./view.ts";
import type { BoardPage, ContextReply, OpenReply, OpenRequest, Refusal, Row, SettingsView, Step, WindowChange, WindowStatus } from "../gen/views.ts";

/// The rows as a part of the page reads them: each by its id, so it is known which ones it drew.
export type Rows = Pick<ReadonlyMap<string, Row>, "get" | "has" | "values">;
type HomeSection = "team" | "attention" | "compose";
export type Screen = {
  section?: HomeSection;
  rows: Rows;
  place: string;
  status?: WindowStatus;
  refusal?: Refusal;
  settings?: SettingsView;
  /// The line the last visit led to. Every visit is a new object, so the same line can be gone to twice.
  line?: Line;
  /// The search over everything, while it is open, and the project it looks in.
  seeking?: { project?: string; words?: string };
};

export type Line = { row: string; inside?: boolean;
  /** The press that said it to several at once: one of the others may hold the line that is shown. */
  round?: number;
  /** It asks the person, who comes to answer it. */
  asks?: boolean;
  /** What was handed out there, whose card is what the line is about. */
  part?: string };
/// One place the person has been, with what only the visit knows of how it was left.
export type Stop = { place: string; section?: HomeSection; line?: Line;
  /** The page of Settings that was open, down to its card, its scope and its search. */
  settings?: Draft;
  /** How far down it was read. A conversation keeps its own place. */
  top?: number };
const front: Stop = { place: "home" };
type Anchor = (open: () => Promise<boolean>) => Promise<boolean>;
export type Pane = { tab: "artifacts" | "context" | "materials" | "file" | "changes" | "plan" | "terminal" | "work" | "team" | "displays"; path?: string; line?: number;
  observation?: number; committed?: boolean;
  /** Read as it was written rather than as it is laid out. */
  raw?: boolean;
  /** Which version is on show, and which one it is set beside. */
  version?: string; against?: string;
  /** Which list it was opened from, so that is where Back leads. Nothing where it was opened from elsewhere on the page. */
  from?: "artifacts" | "changes";
  /** The file a folder was opened to show. */
  at?: string };
/// The order the person gave the groups of an overview, and those they put away.
export type Arrangement = { order: readonly string[]; hidden: readonly string[] };
/// How the person left the list: what is folded away or kept open, how it is sorted and what alone it shows, and the sections and rooms they made that hold
/// nothing yet. What it is grouped by, and what stands in which section, the host keeps. `rails` is how they arranged the overview, for each kind of page.
export type Look = { rails?: Readonly<Record<string, Arrangement>>; folded: Readonly<Record<string, boolean>>; sort: "recent" | "title"; show: string; projects: string[]; empty: readonly string[];
  rooms: readonly { workspace?: string; room: string }[] };
/// How a place was left, where that was not at its last line: the line of the record that stood at the top, the entry it was drawn in and how far that stood
/// from the top, and what the person had folded open or shut.
export type Left = { row: string; entry: string; offset: number; shut?: boolean; folds?: Record<string, boolean> };
/// Where the person is in one place: the line they were led to or were at, how far back they have read and what stands beside it.
export type Reading = { row?: string; tail?: number; pane?: Pane; left?: Left;
  /** What this conversation made is open in the page itself, so the column beside it is in. */
  yielded?: boolean;
  /** The person was writing here when the editor made way for something else. */
  writing?: boolean };

/// The receiving end of OPEN and CHANGE. The watch numbers its steps, and each change follows the step held here.
/// An open names that step and gets only what came after it, while the place on screen goes on changing.
/// What acts on the store is bound to it. What reads goes through `note`, which each part of the page replaces.
export class Store {
  private screen: Screen & { rows: ReadonlyMap<string, Row> } = { rows: new Map(), place: "" };
  private listeners = new Set<() => void>();
  private request: OpenRequest = { place: "home" };
  private held?: Step;
  // The latest open still waiting for its reply, and the changes that can only follow it.
  private asking?: object;
  private early: WindowChange[] = [];
  private pending = false;
  private ask: (request: OpenRequest) => Promise<OpenReply>;
  private schedule: (paint: () => void) => void;
  readonly context: (session: string) => Promise<ContextReply>;
  readonly actions: Actions;
  readonly tasks: ReturnType<typeof taskActions>;
  readonly queue: ReturnType<typeof queueActions>;
  readonly pictures: Pictures;
  readonly editor: ReturnType<typeof settingsEditor>;
  readonly extensions: ReturnType<typeof extensionActions>;
  /// The roles there are at each place that was looked at.
  readonly roles: ReturnType<typeof placedRoles>;
  private placed = new Map<string, Held>();
  /// What the person picked for a conversation to go on with, until the host has been asked.
  readonly choosing: ReturnType<typeof choiceActions>;
  private picked = new Map<string, Picked>();
  private settle = () => settleRoles(this);
  private readings = new Map<string, Reading>();
  private records = new Map<string, BoardPage>();
  private saves: Saves = { queue: new Map() };
  private install: (settings: SettingsView) => void;
  private note: Note = (_, read) => read();
  // How the list was left. The window keeps it between runs (look.ts).
  private looks: Look = { folded: {}, sort: "recent", show: "all", projects: [], empty: [], rooms: [] };
  look() { return this.note("look", () => this.looks); }
  arrange = (change: Partial<Look>) => {
    this.looks = { ...this.looks, ...change };
    this.notify();
  };
  /// Opens the search, with words where the person already typed them elsewhere, moves it to a project or closes it. It answers the key that asked for it, not the next frame.
  seek = (seeking?: Screen["seeking"]) => {
    if (seeking || this.screen.seeking) this.redraw({ seeking });
  };
  /// Something made from the rows, compared by what it says, so a part of the page need not draw for every row it was made from.
  glean<T>(name: string, read: (screen: Screen) => T): T { return this.note("glean/" + name, () => read(this.screen)); }

  // The column the person asked for last, until it has taken the keyboard. One that comes back with its conversation never does.
  private wanted?: Pane;
  wants = (pane?: Pane) => {
    const mine = !!pane && this.wanted === pane;
    if (mine) this.wanted = undefined;
    return mine;
  };
  // The overview and the extensions stay beside whatever is open. An agent's files belong to its conversation and come back with it.
  private beside?: Pane | null;
  /// What stands beside the place on screen. `null` is a column the person put away; nothing at all is one they never chose.
  pane() {
    return this.note("pane", () => {
      const { pane, yielded } = this.reading(this.screen.place);
      return yielded ? null : pane ?? this.beside;
    });
  }
  /// Takes the column in while something of the page's own needs its room, and lets it out again after. One the person asks for meanwhile comes out.
  yielded() { return this.note("yielded", () => !!this.reading(this.screen.place).yielded); }
  yieldPane = (yielded: boolean) => {
    const reading = this.reading(this.screen.place);
    if (!!reading.yielded === yielded) return;
    reading.yielded = yielded;
    this.show({});
  };
  /// Opens where this place has something to show: what came back, or the folder while nothing has.
  openPane = () => {
    const { rows, place } = this.screen, lead = rows.get(place);
    const made = lead?.task || rows.get("place/" + place)?.outputs || lead && returnedParts(rows, lead).length;
    this.choosePane({ tab: made ? "artifacts" : "file" });
  };
  /// The texts read on the desk, kept so that two readings of one file can be compared.
  readonly shelf = new Shelf();
  choosePane = (pane: Pane | null = null, place = this.screen.place) => {
    const stays = pane?.tab === "work" || pane?.tab === "displays";
    this.wanted = pane ?? undefined;
    const reading = this.reading(place), own = reading.pane;
    Object.assign(reading, { pane: stays || !pane ? undefined : pane, yielded: false });
    // A reply belongs to the task being opened. Leave the current conversation's column alone.
    if (place !== this.screen.place) return;
    if (stays) this.beside = pane;
    // Putting an agent's files away gives the column back to what comes out by itself. Putting that away closes it.
    else if (!pane) this.beside = own && this.beside !== null ? undefined : null;
    this.show({});
  };
  /// The places opened lately, in this window and the ones before it, the latest first and each once.
  visited: readonly string[] = [];
  private gone?: () => void;
  /// Tells whoever keeps it between runs that the person went or read somewhere else (lately.ts).
  goes = (gone: () => void) => { this.gone = gone; };
  /// Takes up where the window before this one was.
  recall = (visited: readonly string[], places: ReadonlyMap<string, Left>) => {
    this.visited = visited;
    for (const [place, left] of places) if (visited.includes(place)) Object.assign(this.reading(place), { left, row: left.row });
  };
  left(place: string) { return this.readings.get(place)?.left; }
  /// Notes the line a place is read at. Without one it is at its last line, where it opens by itself.
  leave = (place: string, left?: Left) => {
    Object.assign(this.reading(place), { left }, left && { row: left.row });
    this.gone?.();
  };
  reading(place: string) {
    if (!this.readings.has(place)) this.readings.set(place, {});
    return this.readings.get(place)!;
  }

  constructor(ask: Store["ask"], schedule: Store["schedule"], context: Store["context"],
    invoke: Invoke = async () => ({ refusal: unavailable, retryable: false }),
    apply?: (general: SettingsView["general"]) => void, keeper?: DraftKeeper) {
    this.ask = ask;
    this.schedule = schedule;
    this.context = context;
    this.actions = new Actions(invoke, () => this.visitStarted(), () => { this.choosing?.settle(); this.notify(); }, keeper);
    this.choosing = choiceActions(this.actions, this.read, this.picked);
    this.tasks = taskActions(this.actions, this.records, row => blank(this, row));
    this.extensions = extensionActions(this.actions, this.read);
    this.queue = queueActions(this.actions);
    this.roles = placedRoles(this.actions, this.read, this.placed, this.settle);
    this.pictures = keptPictures(this.actions);
    this.install = settings => {
      this.settingsStream = this.screen.status?.stream;
      apply?.(settings.general);
      const before = this.screen.settings;
      this.show({ settings });
      refreshRoles(this, before);
    };
    this.editor = settingsEditor(this.actions, this.read, this.install, this.saves, this.turn);
  }

  private settingsStream?: number;

  // What a press created opens as soon as its row is here, if the person is still where they pressed.
  private visitStarted() {
    const place = this.actions.takeDestination(this.screen.rows);
    if (place) void this.open({ place });
  }

  read = (): Screen => this.screen;
  /// The same store for one part of the page, which notes everything read through it.
  through(note: Note): Store {
    const rows: Screen["rows"] = {
      get: id => note("row/" + id, () => this.screen.rows.get(id)),
      has: id => note("has/" + id, () => this.screen.rows.has(id)),
      values: () => note("rows", () => this.screen.rows).values(),
    };
    const screen = new Proxy({} as Screen, {
      get: (_, key: keyof Screen) => key === "rows" ? rows : note(key, () => this.screen[key]),
    });
    const actions = this.actions.through(note);
    return Object.assign(Object.create(this), { note, actions, read: () => screen, tasks: taskActions(actions, this.records, row => blank(this, row)), queue: queueActions(actions),
      editor: settingsEditor(actions, () => screen, this.install, this.saves, this.turn), extensions: extensionActions(actions, () => screen),
      roles: placedRoles(actions, () => screen, this.placed, this.settle), choosing: choiceActions(actions, () => screen, this.picked) });
  }
  list(kind: string) {
    return this.note("kind/" + kind, () => [...this.screen.rows.values()].filter(row => row.kind === kind));
  }
  text(id: string) { return this.note("text/" + id, () => this.screen.rows.get(id)?.text); }
  /// The listed work with something the person has not seen, by id, so a change to what it says is not a change here.
  unread() {
    return this.note("unread", () => this.screen.rows.get("sessions")?.children.filter(id => {
      const nav = this.screen.rows.get(id)?.navigation;
      return nav?.unread && !nav.muted && !nav.archived;
    }) ?? []);
  }
  receipts() {
    // A late acknowledgement advances the row version, keeping the original ending in order.
    return this.list("receipt").toSorted((a, b) => b.evidence.seq - a.evidence.seq).map(row => row.receipt!);
  }
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };

  private heard?: (screen: Screen) => void;
  /// Hears every picture as it arrives. What draws waits for a frame, and a window out of sight has none.
  hear = (listen: (screen: Screen) => void) => { this.heard = listen; };

  private way?: Visit;
  /// The window lends its way of going to a place, so that the desktop can bring the person back to one.
  leads = (visit: Visit) => { this.way = visit; };
  bring = (place: string) => {
    this.seek();
    this.way?.(place, place === "home" ? "attention" : "answer");
  };

  private notify() {
    this.listeners.forEach(listener => listener());
  }

  // The person's own presses are visible immediately, even while a watch paint is queued.
  private redraw(values: Partial<Store["screen"]>) {
    this.screen = { ...this.screen, ...values };
    this.notify();
  }

  private show(values: Partial<Store["screen"]>) {
    const refresh = values.rows?.has("settings") &&
      (values.rows.get("settings")!.version !== this.screen.rows.get("settings")?.version ||
        values.status && values.status.stream !== this.settingsStream);
    this.actions.reconcile(values.rows, values.status?.asks);
    this.screen = { ...this.screen, ...values };
    this.heard?.(this.screen);
    this.choosing.settle();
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
    // The last complete picture stays on screen, but a new stream cannot add to it.
    if (this.held?.stream !== next.stream) this.held = undefined;
    this.show({ status: next });
    if (next.ready && !this.held && !this.asking) void this.retry();
  }

  private anchor?: Anchor;
  // Only a delivered OPEN moves the cursor. Reloads and reading older rows stay on this visit. Two lines of one place are two stops.
  private trail: Stop[] = [];
  private cursor = -1;
  private destination?: number;
  private section?: HomeSection;
  private line?: Line;
  /// The visit on screen. Every visit is one object for as long as it can be gone back to.
  stop() { return this.note("stop", () => this.trail[this.cursor]); }
  canTravel(step: -1 | 1) { return this.note("travel/" + step, () => this.trail[this.cursor + step] !== undefined); }
  travel = (step: -1 | 1) => {
    const destination = this.cursor + step;
    const stop = this.trail[destination];
    if (!stop) return Promise.resolve(false);
    if (stop.place === "settings") {
      // From one page of Settings to another nothing has to be asked for first.
      const inside = this.screen.place === "settings";
      if (inside) {
        this.trail[this.cursor]!.settings = this.actions.draft("settingsSearch");
        this.cursor = destination;
      }
      const opened = stop.settings && this.editor.reopen(stop.settings);
      if (inside) return Promise.resolve(opened).then(() => true);
    }
    // A place left at some other line is returned to where the reader left it. Within one place the stop says where.
    const line = stop.place === this.screen.place ? stop.line : undefined;
    return this.open({ place: stop.place }, undefined, { destination, line, section: stop.section });
  };

  // Another page of Settings is a stop of its own, so Back leads through them. A card that opens on the same page is not.
  private turn = (next: Section) => {
    const here = this.trail[this.cursor], now = this.actions.draft("settingsSearch");
    if (this.screen.place !== "settings" || !here || sectionOf(now) === next) return;
    here.settings = now;
    this.trail.splice(++this.cursor, Infinity, { place: "settings" });
  };
  /// Where the person was when they opened Settings, whatever they have read there since. A place that is gone gives way to the one before it, and Home is
  /// always there.
  origin() {
    return this.note("origin", () => this.trail.slice(0, this.cursor)
      .findLast(({ place }) => place === "home" || place !== "settings" && this.screen.rows.has(place)) ?? front);
  }
  /// Leaves Settings for that place in one move. Settings stays ahead, a step forward from there.
  comeBack = () => {
    const stop = this.origin(), at = this.trail.indexOf(stop);
    return this.open({ place: stop.place }, undefined, { section: stop.section, destination: at < 0 ? undefined : at });
  };

  /// Opens the place that was open last, which the host knows, down to the line it was read at, which only this computer does.
  resume = () => this.open({ place: "workspace", anchor: this.left(this.visited[0] ?? "")?.row });
  retry = () => this.open(this.request, this.anchor, { destination: this.destination, line: this.line, section: this.section });
  more = (anchor?: Anchor) => {
    const { place } = this.screen;
    return this.open({ place, tail: (this.reading(place).tail ?? 50) + 50 }, anchor);
  };
  /// Opens or closes one of Home's panels. The host samples the machine only for a page that asks, so ask again.
  monitor = (kind: string) => {
    this.actions.edit("monitor", { kind });
    if (this.screen.place === "home") void this.retry();
  };
  /// Goes on to a line of the place that has just opened, as part of the same visit.
  lead = (line: Line) => {
    this.reading(this.screen.place).row = line.row;
    this.show({ line });
  };
  /// Reads back to one line of this place, however far up it is. What is already here stays.
  reach = (row: string) => this.open({ place: this.screen.place, anchor: row });
  dependencyPage = (id: string, page: number) =>
    this.open({ place: this.screen.place, machine: this.request.machine, pages: { ...this.request.pages, [id]: page } });

  /// Shows a place, at one of its lines when a search or a return leads to one. The line is read however far back it stands. `from` is the
  /// line the reader leaves for another of the same place, so going back returns there.
  open = (request: OpenRequest, anchor?: Anchor, { destination, line, from, section }: { destination?: number; line?: Line; from?: string; section?: HomeSection } = {}) => {
    const here = this.trail[this.cursor];
    if (line && from && here?.place === request.place) here.line ??= { row: from };
    if (request.place !== this.request.place) this.actions.leave();
    if (line) Object.assign(this.reading(request.place), { row: line.row });
    const reading = this.readings.get(request.place);
    if (reading?.tail && !request.tail) request = { ...request, tail: reading.tail };
    if (reading?.row && !request.anchor) request = { ...request, anchor: reading.row };
    this.request = request;
    this.anchor = anchor;
    this.destination = destination;
    this.section = request.place === "home" ? section : undefined;
    this.line = line;
    if (this.screen.refusal) this.show({ refusal: undefined });
    const load = () => this.load(request);
    return anchor ? anchor(load) : load();
  };

  private async load(request: OpenRequest): Promise<boolean> {
    const mine = this.asking = {}, requestedAt = this.screen.status?.revision;
    // The host looks at the machine only while its panel is open.
    const machine = request.place === "home" && !this.section && this.actions.draft("monitor").kind === "machine" || undefined;
    try {
      const { status, snapshot, refusal } = await this.ask({ ...request, machine, held: this.held });
      if (mine !== this.asking) return false;
      const current = this.screen.status;
      const latest = current && current.revision > status.revision ? current : status;
      // Reopen only when a newer status overtook this request. The same stale reply cannot trigger another open on its own.
      if (latest !== status && latest.revision !== requestedAt && latest.ready && (!snapshot || status.stream !== latest.stream)) return this.load(request);
      this.asking = undefined;
      if (!snapshot || status.stream !== latest.stream || !latest.ready) {
        this.show({ status: latest, refusal: refusal ?? unavailable });
        return false;
      }
      const { place, seq, since } = snapshot, held = since == null ? undefined : this.held;
      // Changes can overtake a reply that had nothing new to bring. What they brought is newer.
      const rows = !held ? new Map(snapshot.rows.map(row => [row.id, row]))
        : seq > held.seq ? this.changed(snapshot.rows, snapshot.gone) : this.screen.rows;
      this.held = { stream: status.stream, seq: Math.max(seq, held?.seq ?? 0) };
      if (request.place === "workspace") this.request = { place };
      this.anchor = undefined;
      if (request.anchor || request.tail) {
        // The button above the lines and the mark between them are not lines of the record.
        const lines = rows.get("place/" + place)?.children.filter(id => !["earlier", "new"].includes(rows.get(id)?.kind ?? "")) ?? [];
        this.reading(place).tail = Math.max(request.tail ?? 50, lines.length);
      }
      const line = this.line, section = this.section, here = this.trail[this.cursor];
      if (here?.place === "settings" && place !== "settings") here.settings = this.actions.draft("settingsSearch");
      if (this.destination !== undefined && this.trail[this.destination]?.place === place) this.cursor = this.destination;
      else if (here?.place !== place || here?.section !== section || line && line.row !== here?.line?.row)
        this.trail.splice(++this.cursor, Infinity, { place, line, section });
      this.destination = this.line = undefined;
      this.visited = [place, ...this.visited.filter(other => other !== place)].slice(0, 20);
      this.gone?.();
      // An explicit visit can win the race with workspace before any place has painted.
      const moved = request.place !== "workspace" && this.screen.place !== place;
      if (moved) this.wanted = undefined;
      this.show({ place, section, rows, status: latest, refusal: undefined, line: line && { ...line } });
      // The last window may have closed before it heard about something it sent.
      this.actions.rejoin();
      if (moved && rows.has("sessions")) void this.actions.run(place, seq, "select");
      for (const event of this.early.splice(0).sort((a, b) => a.change.seq - b.change.seq)) this.receive(event);
      // Whoever asked may move the focus into the new place next.
      this.notify();
      return true;
    } catch {
      if (mine !== this.asking) return false;
      this.asking = undefined;
      this.early = [];
      this.show({ refusal: unavailable });
      return false;
    }
  }

  private changed(upsert: Row[], remove: string[] = []) {
    const rows = new Map(this.screen.rows);
    for (const id of remove) rows.delete(id);
    for (const row of upsert) rows.set(row.id, row);
    return rows;
  }

  receive(event: WindowChange) {
    const { stream, change: { seq, upsert, remove } } = event, { held } = this;
    const next = held?.stream === stream ? seq - held.seq : undefined;
    if (next !== undefined && next <= 0) return;
    if (next === 1) {
      this.held = { stream, seq };
      this.show({ rows: this.changed(upsert, remove) });
    } else if (this.asking) this.early.push(event);
    // Something was missed. After a failed open the reader decides when to ask again.
    else if (next && !this.screen.refusal) void this.retry();
  }
}
