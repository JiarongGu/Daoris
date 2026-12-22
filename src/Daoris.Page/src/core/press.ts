import { IpcErrorCodes, ShenoraError } from "@shenora/react";
import type { Permission, PressReply, PressRequest, Row } from "../gen/views.ts";

export type Draft = {
  text: string;
  title?: string;
  branch?: string;
  task?: boolean;
  parts?: { title: string; brief: string; role: string; tasks?: string[] }[];
  ordered?: boolean;
  tasks?: string[];
  subtree?: boolean;
  tree?: number;
  folder?: string;
  role?: string;
  workspace?: string;
  repository?: string;
  room?: string;
  provider?: string;
  kind?: string;
  key?: string;
  scope?: string;
  replaces?: string;
  /** A lesson's reason, who it is for, and whether the edit ends the one it replaces. */
  why?: string;
  audience?: "project" | "role";
  withdraw?: boolean;
  revision?: string;
  source?: string;
  path?: string[];
  reset?: boolean;
  /** Text files for the next request and the current selection still being read. */
  materials?: { name: string; text: string }[];
  unreadable?: string[];
  reading?: ReadonlyMap<string, File>;
};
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
  finish?: () => void;
};

export const definite = (reply?: PressReply) => !!reply && !(reply.refusal && reply.retryable);
export const waitsForHost = (verb: string) => ["folder", "stop", "interrupt", "resume", "move"].includes(verb);
export const sessionEdits = ["pin", "unpin", "archive", "unarchive", "mute", "unmute", "unread", "seen", "rename", "group"];

// A dialog may still be open, or its reply may have been lost. The host
// joins the same dialog or returns the choice already made for this key.
export function canRetry({ request, reply }: Operation) {
  return reply ? !definite(reply) : request.verb === "folder";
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
  private paint: () => void;
  constructor(invoke: Invoke, started: (id: string) => void, paint = () => {}) {
    this.invoke = invoke;
    this.started = started;
    this.paint = paint;
  }
  draft(row: string) {
    let value = this.drafts.get(row);
    if (!value) this.drafts.set(row, value = { text: "" });
    return value;
  }
  edit(row: string, patch?: Partial<Draft>, clear?: string) {
    if (clear) this.replace(this.operation(row, clear));
    if (patch) this.drafts.set(row, { ...this.draft(row), ...patch });
    else this.drafts.delete(row);
    if (patch && Object.keys(patch).some(key => key !== "text")) this.replace(this.operation(row, "preview"));
    this.paint();
  }
  operation(row: string, verb: string) {
    for (const op of this.operations.values())
      if (op.absent !== "replaced" && op.request.row === row && op.request.verb === verb) return op;
  }
  forRow(row: string) {
    return [...this.operations.values()].filter(op => op.request.row === row && !op.absent);
  }
  unconfirmed() {
    return [...this.operations.values()].filter(op => op.absent && op.reply && !definite(op.reply));
  }
  failedReads() {
    return [...this.operations.values()].filter(op => op.request.verb === "seen" && op.reply?.refusal)
      .map(op => op.request.row);
  }
  private replace(op?: Operation) {
    if (!op) return;
    if (["preview", "select", "seen", "read"].includes(op.request.verb) || definite(op.reply)) {
      op.finish?.();
      this.operations.delete(op.request.operationId);
    } else op.absent = "replaced";
  }

  // A retry keeps the original press's intent. Leaving Home cancels it even
  // when the session reply or the row itself arrives after the return.
  leaveHome() {
    for (const press of this.operations.values()) press.navigation = undefined;
  }
  takeDestination(rows: ReadonlyMap<string, Row>) {
    for (const press of this.operations.values()) {
      const place = press.navigation?.destination;
      if (!place || !rows.has(place)) continue;
      this.leaveHome();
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

  reconcile(rows?: ReadonlyMap<string, Row>, cards?: Permission[]) {
    // A committed entry can reach the watch before the bridge answers.
    if (rows && this.operations.size) for (const row of rows.values()) {
      const id = row.evidence.entry?.operationId;
      const op = id && this.operations.get(id);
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
        if (definite(op.reply) && (op.absent || current && version < current.version && !op.navigation?.destination))
          this.operations.delete(operationId);
      }
    }
    // A reason can have been typed without pressing Answer.
    if (live) for (const row of this.drafts.keys())
      if (row.startsWith("ask/") && !live.has(row)) this.drafts.delete(row);
  }
  private readingFiles(row: string, verb: string) {
    return !!this.drafts.get(row)?.reading && ["send", "start", "open", "redirect"].includes(verb);
  }
  busy(row: string, verb: string) {
    if (this.readingFiles(row, verb)) return true;
    const action = this.operation(row, verb);
    return !!action && !definite(action.reply);
  }
  async run(row: string, version: number, verb: string, payload?: unknown, settled?: Operation["settled"],
    lifetime: Operation["lifetime"] = "row",
    { related, navigate = verb === "start" }: { related?: (op: Operation) => boolean; navigate?: boolean } = {}) {
    if (this.readingFiles(row, verb) && !(verb === "send" && payload)) return;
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
    this.replace(prior);
    if (group) {
      for (const op of group) if (definite(op.reply)) this.replace(op);
    } else if (verb === "resume" || verb === "stop") this.replace(this.operation(row, verb === "resume" ? "stop" : "resume"));
    const draft = verb === "send" && payload ? { text: (payload as Draft).text } : this.draft(row);
    const request = { row, version, verb, payload: payload ?? (["start", "send", "preview"].includes(verb) ? draft : undefined),
      operationId: crypto.randomUUID() };
    const op: Operation = { request, draft, settled, lifetime, navigation: navigate ? {} : undefined };
    this.operations.set(request.operationId, op);
    return this.submit(op);
  }
  async retry(id: string) {
    const op = this.operations.get(id);
    if (op && canRetry(op)) await this.submit(op);
  }
  discard(id: string) {
    const op = this.operations.get(id);
    if (!op?.reply || definite(op.reply)) return;
    op.finish?.();
    this.operations.delete(id);
    if (op.request.verb === "start") this.clearSubmitted(op);
    this.paint();
  }
  private clearSubmitted({ request: { row, verb }, draft }: Operation) {
    if ((verb === "start" || verb === "send" || row.startsWith("map/") && verb !== "refresh") && draft === this.drafts.get(row))
      this.drafts.set(row, { ...draft, text: "", materials: undefined, unreadable: undefined });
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
    if (operation.absent && definite(reply)) this.operations.delete(operationId);
    if (definite(reply)) operation.settled?.(reply, !!operation.navigation);
    if (reply.refusal) return;
    if (verb === "folder" && reply.folder) {
      this.drafts.set(row, { ...this.draft(row), folder: reply.folder });
    }

    this.clearSubmitted(operation);
    if (operation.navigation && reply.session) {
      operation.navigation.destination = "session/" + reply.session;
      this.started(operation.navigation.destination);
    }
  }

  private submit(op: Operation) {
    op.finish?.();
    op.reply = undefined;
    return new Promise<void>(resolve => {
      const receive = (reply: PressReply) => {
        // A late definite answer settles the key. An old attempt's failure cannot undo a retry.
        if (op.finish !== finish && !definite(reply)) return;
        this.completed(op, reply);
        this.paint();
      };
      const timer = waitsForHost(op.request.verb) ? undefined
        : setTimeout(() => receive({ refusal: { words: { key: "views.pressTimeout" } }, retryable: true }), 30_000);
      const finish = op.finish = () => { clearTimeout(timer); resolve(); };
      this.paint();
      const failed = (error: unknown) => receive(failedPress(op.request.verb, error));
      try { this.invoke(op.request).then(receive, failed); }
      catch (error) { failed(error); }
    });
  }
}
