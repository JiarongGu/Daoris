import type { Permission, PressReply, PressRequest, Row } from "../gen/views.ts";

export type Draft = {
  text: string;
  folder?: string;
  role?: string;
  workspace?: string;
  repository?: string;
  room?: string;
};
export type Invoke = (request: PressRequest) => Promise<PressReply>;
type Operation = { request: PressRequest; reply?: PressReply; draft: Draft };

// Only presentation belongs here. Draw each offered act in its slot, without
// interpreting session state or deriving the availability of another act.
export function controls(row: Row) {
  const header: string[] = [], composer: string[] = [];
  for (const name of row.acts) (name === "send" || name === "interrupt" ? composer : header).push(name);
  return { header, composer };
}

export const askRow = (card: Permission) => "ask/" + card.seq;
const groups = [["stop", "resume"], ["interrupt", "send"]];

// One row version owns its presses. Their insertion order is the person's
// order even if a retry or the original response arrives out of order.
class Presses {
  readonly version: number;
  private verbs = new Map<string, Operation>();

  constructor(version: number) {
    this.version = version;
  }

  get(verb: string) { return this.verbs.get(verb); }
  retire(verb: string) { this.verbs.delete(verb); }

  begin(request: PressRequest, draft: Draft) {
    const operation: Operation = { request, draft };
    this.retire(request.verb);
    this.verbs.set(request.verb, operation);
    return operation;
  }

  retry(verb: string, id?: string) {
    const prior = this.get(verb);
    if (!prior?.reply?.refusal || !prior.reply.retryable) return;
    if (id !== undefined && prior.request.operationId !== id) return;
    delete prior.reply;
    return prior;
  }

  finish(operation: Operation, reply: PressReply) {
    const { verb } = operation.request;
    if (this.get(verb) !== operation) return false;
    operation.reply = reply;
    if (reply.refusal) return false;
    const group = groups.find(names => names.includes(verb));
    if (group) for (const earlier of this.verbs.keys()) {
      if (earlier === verb) break;
      if (group.includes(earlier)) this.retire(earlier);
    }
    return true;
  }
}

/// Keep draft ownership across places, snapshot replacement and a temporary
/// permission prompt. The submitted draft and the current edit can differ.
export class Actions {
  private drafts = new Map<string, Draft>();
  private presses = new Map<string, Presses>();
  // A row version can advance because of the submitted message itself.
  // Keep its draft and navigation effects until a later submission takes over.
  private submitting = new Map<string, Operation>();
  private invoke: Invoke;
  private started: (id: string) => void;
  private listeners = new Set<() => void>();
  private revision = 0;
  constructor(invoke: Invoke, started: (id: string) => void) {
    this.invoke = invoke;
    this.started = started;
  }
  read = () => this.revision;
  subscribe = (listener: () => void) => {
    this.listeners.add(listener);
    return () => { this.listeners.delete(listener); };
  };
  private paint() {
    this.revision++;
    this.listeners.forEach(listener => listener());
  }
  draft(row: string) {
    let value = this.drafts.get(row);
    if (!value) this.drafts.set(row, value = { text: "" });
    return value;
  }
  edit(row: string, patch: Partial<Draft>) {
    this.drafts.set(row, { ...this.draft(row), ...patch });
    if (Object.keys(patch).some(key => key !== "text")) this.presses.get(row)?.retire("preview");
    this.paint();
  }
  operation(row: string, verb: string) { return this.presses.get(row)?.get(verb); }

  // An explicit removal advances the row version. Merely navigating away
  // or freezing the stream says nothing about an absent row.
  reconcile(rows?: ReadonlyMap<string, Row>, cards?: Permission[], removed?: ReadonlyMap<string, number>) {
    const live = cards && new Map(cards.map(card => [askRow(card), card.version]));
    for (const [row, { version }] of this.presses) {
      if (row.startsWith("ask/")) {
        if (live && live.get(row) !== version) this.presses.delete(row);
      } else {
        const id = row === "home" ? "place/home" : row;
        const current = rows?.get(id)?.version ?? removed?.get(id);
        if (current !== undefined && current > version) this.presses.delete(row);
      }
    }
    // A reason can have been typed without pressing Answer.
    if (live) for (const row of this.drafts.keys())
      if (row.startsWith("ask/") && !live.has(row)) this.drafts.delete(row);
  }
  busy(row: string, verb: string) {
    const action = this.operation(row, verb);
    return !!action && !action.reply;
  }
  async run(row: string, version: number, verb: string, payload?: unknown) {
    let current = this.presses.get(row);
    if (!current || current.version !== version) {
      current = new Presses(version);
      this.presses.set(row, current);
    }
    if (this.busy(row, verb)) return;
    const draft = this.draft(row);
    const writing = verb === "start" || verb === "send";
    const request = { row, version, verb, payload: payload ?? (writing || verb === "preview" ? draft : undefined),
      operationId: crypto.randomUUID() };
    return this.submit(current.begin(request, draft));
  }
  async retry(row: string, verb: string, id?: string) {
    const prior = this.presses.get(row)?.retry(verb, id);
    if (prior) await this.submit(prior);
  }
  private completed(operation: Operation, reply: PressReply) {
    const { request, draft } = operation;
    const { row, verb } = request;
    const current = this.presses.get(row)?.finish(operation, reply);
    if (verb === "folder" && current && reply.folder) {
      this.drafts.set(row, { ...this.draft(row), folder: reply.folder });
    }

    if (this.submitting.get(row) !== operation) return;
    this.submitting.delete(row);
    if (reply.refusal) return;

    // An edit while this call was pending belongs to the next press.
    if (draft === this.draft(row)) this.drafts.set(row, { ...draft, text: "" });
    if (reply.session) this.started("session/" + reply.session);
  }

  private async submit(operation: Operation) {
    const { request } = operation;
    const { row, verb } = request;
    if (verb === "start" || verb === "send") this.submitting.set(row, operation);
    this.paint();
    let reply: PressReply;
    try { reply = await this.invoke(request); }
    catch {
      reply = { refusal: { words: { key: "views.unavailable" } }, retryable: verb !== "answer" };
    }
    this.completed(operation, reply);
    this.paint();
  }
}
