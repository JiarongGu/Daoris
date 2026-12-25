import { IpcErrorCodes, ShenoraError } from "@shenora/react";
import type { KeptFile, Permission, PluginPackage, PressReply, PressRequest, Row, Words } from "../gen/views.ts";
import type { DraftKeeper } from "./drafts.ts";
import { free, numbered } from "./names.ts";
import type { Rows } from "./store.ts";
import type { Note } from "./view.ts";

export type Quote = { text: string; from?: Words };
/// A line a lesson comes from, with whose words it holds. `text` is what the person keeps of them, and all of them where that is the same or nothing.
export type Cite = { line: string; who: Words; said: string; text: string };
/// A file that goes with the words: its exact text, or where Daoris keeps it as it was given.
export type Material = { name: string; text: string; file?: KeptFile };
/// One thing handed on from a task or a conversation, in the fields Work takes. Without a place it goes on where it came from. A room is one of a workspace.
export type Part = { title: string; brief: string; role: string; companion?: string; workspace?: string; repository?: string; room?: string; /** The repository is made there first. */ create?: boolean;
  tasks?: string[]; /** The files that go along, by name. */ materials?: string[] };
/// A companion asked into a chat, and what they are there as.
export type Called = { companion: string; role: string };
/// How the words of a chat name somebody who is not in it yet.
export const joins = (companion: string) => "companion/" + companion;
export type Draft = {
  text: string;
  title?: string;
  branch?: string;
  /** The opening goes to one agent, not to a task. */
  direct?: boolean;
  parts?: Part[];
  /** What this form was begun with, from the box of the task or the conversation. It leaves the box once the form has gone out. */
  brought?: Pick<Draft, "text" | "quotes" | "materials">;
  ordered?: boolean;
  tasks?: string[];
  subtree?: boolean;
  tree?: number;
  /** An empty one is the person's word that the work needs none. */
  folder?: string;
  /** The place was filled in from the last conversation, and the person has not chosen it. */
  guessed?: boolean;
  role?: string;
  /** Who takes it up, by the id the settings name them by. Without one it is nobody in particular. */
  companion?: string;
  /** The others who hear the opening with them, each in a session of their own (note 152). In the chat, those who have yet to join and what they were asked in as. */
  others?: Called[];
  /** Companions whose roles the person chose in this opening, even where they chose the suggested role. */
  fixedRoles?: string[];
  /** The conversation the person had the first of them in, where this opening leads back to (note 167). Nothing of it goes along. */
  met?: string;
  /** Whom of a chat the words are for: sessions that are in it, and companions who join with them. An empty list is everyone there. */
  to?: string[];
  /** `to` was filled in for whoever missed these words, and the person did not choose it. This is whom the box was for, and is for again once the words are gone. */
  back?: string[];
  workspace?: string;
  repository?: string;
  room?: string;
  /** The heading of the list new work was begun under. It is put there once it is listed. */
  group?: string;
  provider?: string;
  model?: string;
  /** How hard it thinks and the account it is held to, both of this provider. Without them it goes by the model's own default and by whichever account is free. */
  effort?: string;
  account?: string;
  /** The line of a conversation a new direction leaves from, and whether these words take that line's place. */
  from?: { entry: number; instead?: boolean };
  kind?: string;
  key?: string;
  scope?: string;
  replaces?: string;
  /** A lesson's reason, who it is for, and whether the edit ends the one it replaces. */
  why?: string;
  audience?: "project" | "role" | "companion";
  withdraw?: boolean;
  /** The lines of the conversation it came from, in the order they were chosen. */
  cites?: Cite[];
  revision?: string;
  source?: string;
  path?: string[];
  reset?: boolean;
  /** The words an editor was opened on. */
  initial?: string;
  /** A setting being edited: the reading it was opened on and where in Settings it was opened. */
  seen?: string;
  home?: { kind: string; key: string; role: string; text: string; scope?: string };
  /** Files for the next request and the current selection still being read. */
  materials?: Material[];
  /** Files that could not be added, to be read again or let go, and those still being read. Each is under the name it has here. */
  unreadable?: ReadonlyMap<string, File>;
  reading?: ReadonlyMap<string, File>;
  /** Passages the words answer. They stand quoted above them when they are sent. */
  quotes?: Quote[];
  /** Files that were too large to keep while the window was closed, by name. */
  lost?: string[];
  /** The editor is open wide for writing at length. */
  roomy?: boolean;
  /** The conversation an agent drafts this in from the person's wish: the answer they took up last, and what they asked to have changed since. */
  assist?: { session: string; wish: string; taken?: string; asked?: { version: number; text: string; split?: "ask" | false } };
  /** What a folder chosen for a new plugin holds. */
  packages?: PluginPackage[];
  /** What the person wrote here and put away, the last at the end: a form waits here until its act is asked for again. */
  aside?: Draft[];
};

/// The words as they are sent: each passage they answer quoted above them.
export const worded = ({ text, quotes }: Draft) => quotes?.length
  ? [...quotes.map(quote => quote.text.split("\n").map(line => ("> " + line).trimEnd()).join("\n")), text].filter(Boolean).join("\n\n")
  : text;

/// The same words taken apart again, as the host has them. Nothing, where no passage stands above them.
export function unworded(sent: string): { quotes: string[]; text: string } | undefined {
  const lines = sent.split("\n"), quotes: string[] = [], quoted = (at: number) => /^>( |$)/.test(lines[at] ?? "");
  let at = 0;
  while (quoted(at)) {
    const from = at;
    while (quoted(at)) at++;
    if (lines[at] !== "") return;
    quotes.push(lines.slice(from, at++).map(line => line.slice(2)).join("\n"));
  }
  const text = lines.slice(at).join("\n");
  return quotes.length && text.trim() ? { quotes, text } : undefined;
}

/// The quotations of a lesson as Work takes them. A line that was not shortened goes by its place alone.
export const cited = ({ cites }: Draft) => cites?.map(({ line, said, text }) => ({ line, text: text.trim() && text.trim() !== said.trim() ? text.trim() : undefined }));

/// Whether there is anything to send yet. Whether it may be sent is the host's to say.
export const written = ({ text, quotes, materials }: Draft) => !!(text.trim() || quotes?.length || materials?.length);

/// The first words of a draft, or what goes in their place.
export const gist = ({ text, quotes, materials }: Draft) => text.trim() || quotes?.[0]?.text || materials?.[0]?.name;

// What there is of the person's own in a draft: in a form that hands work on, what the first of its parts says. An editor that opened on words that were already
// somewhere holds nothing until they are changed.
export const begun = (draft: Draft) => draft.kind === "split" ? draft.parts?.map(({ title, brief }) => title.trim() || brief.trim()).find(Boolean)
  : written(draft) && (draft.text !== draft.initial || draft.materials?.length || draft.quotes?.length) ? gist(draft)
  : draft.kind && (draft.why?.trim() || draft.title?.trim()) || undefined;

/// What sending takes out of a draft. Where it goes and who does it stay for the next one.
export const emptied: Draft = { text: "", quotes: undefined, materials: undefined, unreadable: undefined, lost: undefined, roomy: undefined };

const among = <T>(some: T[] = [], all: T[] = []) => some.every(item => all.includes(item));

/// Whether an editor still shows everything that was sent from it, with whatever was added since.
const holds = (now: Draft | undefined, sent: Draft) => !!now && now.text.startsWith(sent.text) && among(sent.quotes, now.quotes) && among(sent.materials, now.materials);

// Opening the box wide or choosing a role while a press is on its way changes nothing about what was sent.
export const unchanged = (sent: Draft, now?: Draft) => !!now && holds(now, sent) && holds(sent, now);

/// Every item of these lists once, or nothing at all.
export const union = <T>(...lists: (readonly T[] | undefined)[]) => {
  const all = [...new Set(lists.flatMap(list => list ?? []))];
  return all.length ? all : undefined;
};

/// What is left in the editor once part of it has been sent: whatever the person added while it was on its way.
function remaining(now: Draft, sent: Draft): Draft {
  const rest = <T>(all?: T[], gone?: T[]) => union(all?.filter(item => !gone?.includes(item)));
  return { ...now, text: now.text.startsWith(sent.text) ? now.text.slice(sent.text.length).trimStart() : now.text,
    quotes: rest(now.quotes, sent.quotes), materials: rest(now.materials, sent.materials), lost: rest(now.lost, sent.lost) };
}

// For whom the box was before it held what somebody had missed.
const regrouped = (draft: Draft): Draft => draft.back ? { ...draft, to: draft.back, back: undefined } : draft;

/// The place a press made: the task or the conversation its reply names.
export const placeOf = (reply?: PressReply) => reply?.taskId ? "task/" + reply.taskId : reply?.session ? "session/" + reply.session : undefined;

// Whom the words are for goes out as the chat's own list, never as the box holds it. Only an opening names others beside them.
const carried = ({ to: _, back: _back, fixedRoles: _fixed, others, ...draft }: Draft, opens = false): Draft =>
  ({ ...draft, ...opens && others && { others }, ...draft.quotes?.length && { text: worded(draft), quotes: undefined } });
const writes = ["send", "start", "open", "redirect"];
// What a role preview does not read. Editing it leaves the preview standing.
const content = new Set(["text", "quotes", "materials", "reading", "unreadable", "lost", "roomy"]);
export type Invoke = (request: PressRequest) => Promise<PressReply>;
type ReadReport = Pick<PressRequest, "version" | "payload">;
const mark = (report: ReadReport) => (report.payload as { mark?: number } | undefined)?.mark;

export type Operation = {
  request: PressRequest;
  draft: Draft;
  reply?: PressReply;
  lifetime: "row" | "independent";
  settled?: (reply: PressReply, navigating: boolean) => void;
  nextRead?: ReadReport;
  navigation?: { destination?: string };
  // A hidden control may return. A replacement (such as a new take) has its own control.
  absent?: "hidden" | "replaced";
  /** The editor its words belong to: the row's own, unless they were written in a box of their own. */
  box: string;
  /** It did not arrive and the editor no longer shows these words. This is the only copy of them, so only the person lets go of it. */
  displaced?: boolean;
  /** Its words come from that editor, so they leave it once they have arrived. */
  own?: boolean;
  /** The person started over while it was on its way: what is in the editor now is another message. */
  rewritten?: boolean;
  finish?: () => void;
};

/// An opening that somebody did not come to. The chat is there, so what is left of it belongs to the box of that chat, and Home can begin another.
export const housed = ({ request, box }: Operation) => request.verb === "start" && box.startsWith("session/");

export const definite = (reply?: PressReply) => !!reply && !(reply.refusal && reply.retryable);
// Words of the person's go with it. Made a second time, they would be heard twice.
const speaks = ({ own, request }: Operation) => own || request.verb === "send";
const unanswered = ({ reply }: Operation) => !!reply && !definite(reply);
/// Whether the person can let go of a press nobody answered. Words of theirs may have been heard all the same, so what became of those is asked instead.
export const canDiscard = (op: Operation) => unanswered(op) && !speaks(op);
export const canCheck = (op: Operation) => unanswered(op) && speaks(op);
// Installing a plugin starts its programs once to list their tools, for as long as each takes to answer.
export const waitsForHost = (verb: string, row?: string) =>
  row === "plugins" || row === "extensions" || ["folder", "stop", "interrupt", "resume", "move"].includes(verb);
export const sessionEdits = ["pin", "unpin", "archive", "unarchive", "mute", "unmute", "unread", "seen", "rename", "group"];
/// Those with no control of their own on the page to say that they failed.
export const quiet = ["seen", "mute", "unmute", "groupBy"];

// A dialog may still be open, or its reply may have been lost. The host
// joins the same dialog or returns the choice already made for this key.
export function canRetry({ request, reply }: Operation) {
  // One the host is only asked about is not made again.
  return reply ? !definite(reply) && !request.rejoin : request.verb === "folder";
}

// Only presentation belongs here. Draw each offered act in its slot, without
// interpreting session state or deriving the availability of another act.
export function controls(row: Row, asks: Permission[] = []) {
  const header: string[] = [], composer: string[] = [];
  for (const name of row.acts) (name === "send" || name === "interrupt" ? composer : header).push(name);
  // STATUS can arrive before the next row paint, or over a frozen stream.
  // Reserve the composer's slot for the card even on that older picture.
  const occupied = asks.some(card => card.session === row.evidence.request?.session);
  return { header, composer: occupied ? [] : composer };
}

export function startControls<T>(control: (name: string) => T) {
  return { folder: control("folder"), preview: control("preview"), start: control("start") };
}

export const askRow = (card: Permission) => "ask/" + card.seq;

export const unavailable = { words: { key: "views.unavailable" } };

const diagnostic = (error: unknown) => error instanceof Error ? error.message
  : typeof error === "string" ? error : undefined;

// A bridge failure leaves the outcome unknown. Keep the diagnostic alongside
// the translated label and let Retry resubmit the original request unchanged.
function failedPress(verb: string, error: unknown): PressReply {
  const words = verb !== "preview" && error instanceof ShenoraError && error.code === IpcErrorCodes.timeout
    ? { key: "views.pressTimeout" }
    : unavailable.words;
  return {
    refusal: { words, text: diagnostic(error) },
    retryable: true,
  };
}

/// Keep draft ownership across places, snapshot replacement and a temporary
/// permission prompt. The submitted draft and the current edit can differ.
export class Actions {
  private drafts = new Map<string, Draft>();
  private operations = new Map<string, Operation>();
  private invoke: Invoke;
  private started: (id: string) => void;
  readonly paint: () => void;
  note: Note = (_, read) => read();
  private keeper?: DraftKeeper;
  constructor(invoke: Invoke, started: (id: string) => void, paint = () => {}, keeper?: DraftKeeper) {
    this.invoke = invoke;
    this.started = started;
    this.paint = paint;
    this.keeper = keeper;
    for (const { row, draft } of keeper?.read() ?? []) this.drafts.set(row, draft);
    // The last window sent these and closed before it heard. Until the host says what became of them their place sends nothing more.
    for (const { row, verb, version, operationId, ...left } of keeper?.sent(box => this.draft(box)) ?? [])
      this.operations.set(operationId, { ...left, request: { row, verb, version, operationId, rejoin: true }, lifetime: "independent", own: true });
  }
  /// Asks the host what became of each press the last window left unanswered, and again after a host that could not say. It never sends one: a press the
  /// record does not hold was not sent.
  rejoin() {
    for (const op of this.operations.values())
      if (op.request.rejoin && !op.finish && !definite(op.reply)) void this.submit(op);
  }
  /// The press the last window left unanswered here. It stands until the person has read what became of it or sends again. Of words from a box of their
  /// own the place only hears where they went.
  departed(row: string) {
    const all = this.on(row).filter(op => op.request.rejoin && op.absent !== "replaced" && (op.box === row || placeOf(op.reply)));
    return all.find(op => !definite(op.reply)) ?? all.at(-1);
  }
  private unanswered(box: string) {
    return [...this.operations.values()].some(op => op.request.rejoin && op.box === box && !definite(op.reply));
  }
  /// Words of this editor that did not arrive and are shown nowhere else, the oldest first. They stand whatever is sent after them.
  returned(row: string) {
    return this.on(row).filter(op => op.displaced && op.box === row);
  }
  private put(row: string, draft?: Draft) {
    const had = this.drafts.get(row);
    // Those who missed some words were filled in for these words alone. Another message is for whoever the box was for before.
    if (draft?.back && (!written(draft) || !draft.text.trim() && had?.text.trim())) draft = regrouped(draft);
    if (draft) this.drafts.set(row, draft); else this.drafts.delete(row);
    this.keeper?.write(row, draft);
    if (had?.back && !draft?.back) for (const op of this.operations.values()) if (op.box === row && op.reply?.missed && !op.displaced) this.replace(op);
  }
  // The words of this box go again to those who missed them, and to nobody else.
  private only(row: string, missed: string[]) {
    const now = this.draft(row);
    this.put(row, { ...now, to: missed, back: now.back ?? now.to ?? [] });
  }
  /// The same drafts and operations for one part of the page, which notes everything read through them.
  through(note: Note): Actions {
    return Object.assign(Object.create(this), { note });
  }
  draft(row: string) {
    return this.note("draft/" + row, () => {
      let value = this.drafts.get(row);
      if (!value) this.drafts.set(row, value = { text: "" });
      return value;
    });
  }
  /// The editors on words that were already somewhere, open or put away, by the start of their names.
  opened(prefix: string) {
    return this.note("opened/" + prefix, () => [...this.drafts].flatMap(([row, { initial, aside }]) => (initial !== undefined || aside) && row.startsWith(prefix) ? [row] : []));
  }
  edit(row: string, patch?: Partial<Draft>, clear?: string) {
    if (clear) this.replace(this.operation(row, clear));
    if (patch?.text !== undefined) for (const op of this.leaving(row)) if (!op.rewritten && !patch.text.startsWith(op.draft.text)) {
      op.rewritten = true;
      this.track(op);
    }
    // Whoever the person names is their own choice, for these words and the next.
    this.put(row, patch && { ...this.draft(row), ...patch.to && { back: undefined }, ...patch });
    if (patch && Object.keys(patch).some(key => !content.has(key))) this.replace(this.operation(row, "preview"));
    this.paint();
  }
  /// What stands in an editor from now on, in the place of everything that did.
  hold(row: string, draft?: Draft) {
    this.put(row, draft);
    this.paint();
  }
  /// Clears an editor and keeps what was in it, for when it is opened again.
  putAway(row: string) {
    const { aside = [], ...now } = this.draft(row);
    this.hold(row, { text: "", aside: [...aside, now] });
  }
  /// The first words of what the person wrote here and has not sent, for a list that leads back to it.
  unsent(row: string) {
    return this.note("unsent/" + row, () => {
      const returned = [...this.operations.values()].filter(op => op.displaced && op.box === row).map(op => op.draft), now = this.drafts.get(row);
      return [now, ...now?.aside?.toReversed() ?? [], ...returned].map(draft => draft && begun(draft)).find(Boolean);
    });
  }
  /// Every editor with words of the person's own that have not gone out, by its name.
  waiting() {
    return this.note("waiting", () => [...new Set([...this.drafts.keys(), ...[...this.operations.values()].flatMap(op => op.displaced ? [op.box] : [])])].filter(row => this.unsent(row) !== undefined));
  }
  /// Brings back the words of a press that failed, in front of what was typed meanwhile, and lets the press go. Until it is known that they failed they stay
  /// where they are, or they could be sent twice.
  takeBack(id: string) {
    const op = this.operations.get(id);
    if (!op?.displaced || !definite(op.reply)) return;
    this.release(op);
    this.restore(op.box, op.draft);
    const missed = op.reply!.missed ?? (op.draft.back && op.draft.to);
    if (!missed) return;
    this.only(op.box, missed);
    this.paint();
  }
  /// Puts words back into an editor, in front of what is there. Words on their way keep the front, so they can still be told from the rest when they arrive.
  /// Those of a new direction open its box again.
  restore(row: string, { text, quotes, materials, lost, from }: Draft) {
    const now = this.draft(row), words = [text, now.text], taken = new Set([...now.materials?.map(m => m.name) ?? [], ...now.reading?.keys() ?? [], ...now.unreadable?.keys() ?? []]);
    // What is here already is not brought twice. Another file under the same name is numbered.
    const back = materials?.filter(m => !now.materials?.some(here => here.name === m.name && here.text === m.text && here.file?.path === m.file?.path))
      .map(m => { const name = free(taken, numbered(m.name)); return name === m.name ? m : { ...m, name }; });
    if (this.leaving(row).length) words.reverse();
    this.put(row, { ...now, from: now.from ?? from, text: words.filter(words => words.trim()).join("\n\n"), quotes: union(quotes, now.quotes),
      materials: union(back, now.materials), lost: union(lost, now.lost) });
    this.paint();
  }
  /// Carries what was written in one editor over to another, where it can still be sent. Words on their way stay until it is known what became of them.
  carry(from: string, to: string) {
    const draft = this.draft(from);
    if (!written(draft) || this.leaving(from).length) return;
    this.edit(from, emptied);
    this.restore(to, { ...draft, from: undefined });
  }
  /// Takes out of an editor what has gone out another way. Whatever was added there since stays.
  taken(row: string, sent: Draft) {
    this.put(row, remaining(this.draft(row), sent));
    this.paint();
  }
  // The words of an opening go on to the chat it made, for those who are not there yet and as what they were asked. Whatever the person began there
  // meanwhile keeps its own hearers, and the first words wait beside it.
  private house(op: Operation, chat: string, missed: string[]) {
    const { draft: { text, quotes, materials, lost, others } } = op, there = this.draft(chat), here = op.box === chat;
    const free = !here && !written(there) && !there.reading && !there.unreadable, asked = others?.filter(one => missed.includes(joins(one.companion)));
    Object.assign(op, { box: chat, lifetime: "independent", absent: undefined, displaced: !free && written(op.draft) || undefined });
    if (!here) this.put(chat, { ...there, others: asked, ...free && { text, quotes, materials, lost, to: missed, back: there.to ?? [] } });
    if (op.displaced) this.track(op);
  }
  // The presses still on their way with what an editor held.
  private leaving(box: string) {
    return [...this.operations.values()].filter(op => op.own && op.box === box && !definite(op.reply));
  }
  // Written down before it leaves, so no moment exists in which it is sent and the next window does not know. What it said goes along, so that what is
  // typed after it is never taken for it.
  private track(op: Operation) {
    const { own, request: { row, verb, version, operationId }, box, draft, rewritten } = op;
    if (own) this.keeper?.sending({ row, verb, version, operationId, box, draft, rewritten }, housed(op));
  }
  private release(op: Operation) {
    op.finish?.();
    this.operations.delete(op.request.operationId);
    if (op.own) this.keeper?.settled(op.request.operationId);
  }
  /// Lets go of a press the person starts over, so its old answer no longer stands beside the new one.
  forget(row: string, verb: string) {
    this.replace(this.operation(row, verb));
    this.paint();
  }
  // An operation settles in place, so note what can change on it as well.
  private on(row: string) {
    const held = () => [...this.operations.values()].filter(op => op.request.row === row || op.box === row);
    this.note("operations/" + row, () => held().flatMap(op => [op, op.reply, op.absent, op.displaced]));
    return held();
  }
  operation(row: string, verb: string) {
    return this.on(row).find(op => op.absent !== "replaced" && op.request.verb === verb && (op.box === row || !housed(op)));
  }
  forRow(row: string) {
    return this.on(row).filter(op => !op.absent);
  }
  unconfirmed() {
    return this.note("unconfirmed", () => [...this.operations.values()].filter(op => op.absent && op.reply && !definite(op.reply)));
  }
  /// The places where an edit of the list that shows nothing where it is made was refused.
  failedEdits() {
    return this.note("failedEdits", () => [...new Set([...this.operations.values()].filter(op => quiet.includes(op.request.verb) && op.reply?.refusal)
      .map(op => op.request.row))]);
  }
  private replace(op?: Operation) {
    if (!op) return;
    if (!op.displaced && (["preview", "select", "seen", "read"].includes(op.request.verb) || definite(op.reply))) this.release(op);
    else op.absent = "replaced";
  }

  // A retry keeps the original press's intent. Visiting another place cancels it,
  // even when the reply or the row itself arrives after the return.
  leave() {
    for (const press of this.operations.values()) press.navigation = undefined;
  }
  takeDestination(rows: Rows) {
    for (const press of this.operations.values()) {
      const place = press.navigation?.destination;
      if (!place || !rows.has(place)) continue;
      this.leave();
      return place;
    }
  }

  async query(row: string, version: number, verb: string, payload?: unknown): Promise<PressReply> {
    try {
      return await this.invoke({ row, verb, operationId: crypto.randomUUID(), version, payload });
    } catch (error) {
      return { refusal: { ...unavailable, text: diagnostic(error) }, retryable: false };
    }
  }

  sendLines(session: Row, path: string, lines: string) {
    return this.run(session.id, session.version, "send", { text: path + "\n" + lines });
  }

  /// Sends what the box of a chat holds to some of those in it, and to whoever joins with these words.
  address({ id, version }: Row, whom: { to: string[]; bring: Called[] }) {
    return this.run(id, version, "send", { ...carried(this.draft(id)), ...whom }, undefined, "row", { own: true });
  }

  reconcile(rows?: Rows, cards?: Permission[]) {
    // A committed entry can reach the watch before the bridge answers. One with a round went to several, and says nothing of the others.
    if (rows && this.operations.size) for (const row of rows.values()) {
      const { operationId: id, round } = row.evidence.entry ?? {};
      const op = id && round === undefined && this.operations.get(id);
      if (op && op.request.verb === "send")
        this.completed(op, { retryable: false, outcome: { key: "views.done.send" } });
    }
    const live = cards && new Map(cards.map(card => [askRow(card), card.version]));
    for (const op of this.operations.values()) {
      const { row, verb, version, operationId } = op.request;
      if (op.absent === "replaced" || op.lifetime === "independent") continue;
      if (row.startsWith("ask/")) {
        if (live && live.get(row) !== version) this.replace(op);
      } else if (rows) {
        const current = rows.get(row === "home" ? "place/home" : row);
        if (verb === "seen") {
          // The watch may confirm a lost reply. A header version says nothing
          // about the position or the exact manual mark the visit reported.
          const nav = current?.navigation, latest = op.nextRead ?? op.request;
          if (nav && nav.seen >= latest.version && (!nav.marked || nav.marked !== mark(latest))) this.replace(op);
          continue;
        }
        const navigation = current?.navigation && (verb === "select" || sessionEdits.includes(verb));
        op.absent = row !== "home" && row !== "sessions" && !navigation && !current?.acts.includes(verb) ? "hidden" : undefined;
        if (definite(op.reply) && !op.displaced && (op.absent || current && version < current.version && !op.navigation?.destination))
          this.operations.delete(operationId);
      }
    }
    if (rows) this.ended(rows);
  }
  // A card can end while its reason is being written: its time runs out, or it is answered somewhere else. Only its receipt says so, for a host that
  // starts again shows no cards at first. What the agent has not heard goes on in the conversation that asked.
  private ended(rows: Rows) {
    for (const [row, { text }] of this.drafts) {
      const receipt = row.startsWith("ask/") ? rows.get("receipt/" + row.slice(4))?.receipt : undefined;
      if (!receipt || receipt.state === "pending" || [...this.operations.values()].some(op => op.request.row === row && !op.reply)) continue;
      this.put(row);
      if (text.trim() && text !== receipt.text && receipt.card.session) this.restore("session/" + receipt.card.session, { text });
    }
  }
  private readingFiles(row: string, verb: string) {
    return !!this.note("reading/" + row, () => this.drafts.get(row)?.reading) && writes.includes(verb);
  }
  busy(row: string, verb: string) {
    if (this.readingFiles(row, verb) || writes.includes(verb) && this.unanswered(row)) return true;
    const action = this.operation(row, verb);
    return !!action && !definite(action.reply);
  }
  async run(row: string, version: number, verb: string, payload?: unknown, settled?: Operation["settled"],
    lifetime: Operation["lifetime"] = "row",
    { related, navigate = verb === "start", own = !payload && (verb === "send" || verb === "start"), box = row }:
      { related?: (op: Operation) => boolean; navigate?: boolean; own?: boolean; box?: string } = {}) {
    // Words given to the press itself are none of the box's.
    const apart = verb === "send" && !!payload && !own;
    if (this.readingFiles(row, verb) && !apart) return;
    if (own) {
      if (this.unanswered(box)) return;
      for (const op of this.operations.values()) if (op.box === box && (op.request.rejoin || housed(op) && !op.displaced)) this.replace(op);
    }
    // Selection belongs to the window. A late receipt for a previous place
    // must neither hold up the next visit nor offer a retry back to it.
    if (verb === "select") for (const op of this.operations.values())
      if (op.request.verb === verb) this.replace(op);
    const group = related && this.forRow(row).filter(related);
    const prior = group ? group.find(op => op.request.verb === verb && !definite(op.reply)) : this.operation(row, verb);
    if (prior && !definite(prior.reply) && verb !== "read") {
      if (verb !== "seen") return;
      // One press in flight per session. A fresh visit may have seen a newer
      // manual mark even when the transcript itself hasn't moved.
      const latest = prior.nextRead ?? prior.request, next = { version, payload };
      if (version < latest.version || version === latest.version && (mark(next) ?? 0) <= (mark(latest) ?? 0)) return;
      if (!prior.reply) {
        prior.nextRead = next;
        return;
      }
    }
    const draft = apart ? { text: (payload as Draft).text } : this.draft(box);
    // The same words going out again carry their refused copy with them.
    for (const op of this.returned(box)) if (definite(op.reply) && holds(draft, op.draft)) this.release(op);
    this.replace(prior);
    if (group) {
      for (const op of group) if (definite(op.reply)) this.replace(op);
    } else if (verb === "resume" || verb === "stop") this.replace(this.operation(row, verb === "resume" ? "stop" : "resume"));
    const request = { row, version, verb, payload: payload ?? (["start", "send", "preview"].includes(verb) ? carried(draft, verb !== "send") : undefined),
      operationId: crypto.randomUUID() };
    const op: Operation = { request, draft, box, settled, lifetime, own, navigation: navigate ? {} : undefined };
    this.operations.set(request.operationId, op);
    this.track(op);
    return this.submit(op);
  }
  async retry(id: string) {
    const op = this.operations.get(id);
    if (op && canRetry(op)) await this.submit(op);
  }
  /// Asks the host what became of words nobody has answered, as the next window would. They may be on record all the same, or still be at work. The answer says
  /// whether they leave the box or can be sent, and until then the box sends nothing.
  async check(id: string) {
    const op = this.operations.get(id);
    if (!op || !canCheck(op)) return;
    const { row, verb, version } = op.request;
    Object.assign(op, { request: { row, verb, version, operationId: id, rejoin: true }, lifetime: "independent", absent: undefined, navigation: undefined });
    return this.submit(op);
  }
  /// Lets go of a press nobody has answered.
  discard(id: string) {
    const op = this.operations.get(id);
    if (!op || !canDiscard(op)) return;
    this.release(op);
    this.paint();
  }
  /// Lets go of a press whose end the person has read, and of the words it still holds.
  dismiss(id: string) {
    const op = this.operations.get(id);
    if (!op || !definite(op.reply)) return;
    this.release(op);
    this.paint();
  }
  private clearSubmitted({ request: { row, verb }, draft, box, own, rewritten }: Operation) {
    const now = this.drafts.get(box);
    // A question that was answered leaves no reason behind.
    if (verb === "answer") this.put(box);
    else if (own && now) {
      // The title and the request for a check went with this task. Keep the place and who was chosen.
      if (unchanged(draft, now)) this.put(box, verb === "branch" ? undefined : { ...now, ...emptied,
        ...verb === "open" ? { title: "", direct: now.companion || now.role?.trim() ? true : undefined } : undefined });
      else if (!rewritten) this.put(box, remaining(now, draft));
    } else if ((verb === "start" || row.startsWith("map/") && verb !== "refresh") && unchanged(draft, now)) this.put(row, { ...now, ...emptied });
    // Where they come from went with the opening. Whoever the person turned to while it was on its way keeps their own.
    const left = this.drafts.get(box);
    if ((verb === "start" || verb === "open") && left?.met && left.met === draft.met) this.put(box, { ...left, met: undefined });
    // Whoever had missed these words has them now, and is there. Any other press of the place says nothing of that.
    if (own && left && draft.back) this.put(box, { ...regrouped(left), others: union(left.others?.filter(one => !draft.to?.includes(joins(one.companion)))) });
  }
  private completed(operation: Operation, reply: PressReply) {
    const { row, verb, operationId } = operation.request;
    if (this.operations.get(operationId) !== operation || definite(operation.reply)) return;
    operation.finish?.();
    operation.finish = undefined;
    operation.reply = reply;
    if (operation.nextRead) {
      const { version, payload } = operation.nextRead;
      this.replace(operation);
      void this.run(row, version, verb, payload);
      return;
    }
    if (verb === "seen" && !definite(reply)) {
      const timer = setTimeout(() => void this.retry(operationId), 2_000);
      operation.finish = () => clearTimeout(timer);
    }
    // What did not arrive is still in the editor, where sending it is a first time, or this press holds the only copy of it. The next window hears of that one too.
    const chat = verb === "start" && reply.missed && placeOf(reply), failed = !chat && (!!reply.refusal || !!reply.unsent);
    const { box, draft, own, rewritten } = operation, now = this.drafts.get(box), some = reply.missed || definite(reply) && draft.back;
    operation.displaced = failed && speaks(operation) && written(draft) && !(rewritten || some ? unchanged(draft, now) : holds(now, draft)) || undefined;
    if (chat) {
      if (box !== chat) this.clearSubmitted(operation);
      this.house(operation, chat, reply.missed!);
    }
    if (definite(reply)) {
      if (operation.absent && !operation.displaced) this.operations.delete(operationId);
      if (own && !operation.displaced) this.keeper?.settled(operationId);
      operation.settled?.(reply, !!operation.navigation);
    }
    // Only the original message goes back to those who missed it. Appended words keep their own audience.
    if (failed && some && now) {
      if (operation.displaced) {
        const left = own && !rewritten && holds(now, draft) ? remaining(now, draft) : now;
        this.put(box, draft.back ? regrouped(left) : left);
      } else if (reply.missed) this.only(box, reply.missed);
    }
    if (failed) return;
    // Whoever asked for the folder knows what it is for.
    if (verb === "folder" && reply.folder && !operation.settled) this.put(row, { ...this.draft(row), folder: reply.folder });

    if (!chat) this.clearSubmitted(operation);
    const place = placeOf(reply);
    if (operation.navigation && place) {
      operation.navigation.destination = place;
      this.started(place);
    }
  }

  private submit(op: Operation) {
    op.finish?.();
    op.reply = op.displaced = undefined;
    return new Promise<void>(resolve => {
      const receive = (reply: PressReply) => {
        // A late definite answer settles the key. An old attempt's failure cannot undo a retry.
        if (op.finish !== finish && !definite(reply)) return;
        this.completed(op, reply);
        this.paint();
      };
      const timer = waitsForHost(op.request.verb, op.request.row) ? undefined
        : setTimeout(() => receive({ refusal: { words: { key: "views.pressTimeout" } }, retryable: true }), 30_000);
      const finish = op.finish = () => { clearTimeout(timer); resolve(); };
      this.paint();
      const failed = (error: unknown) => receive(failedPress(op.request.verb, error));
      try { this.invoke(op.request).then(receive, failed); }
      catch (error) { failed(error); }
    });
  }
}
