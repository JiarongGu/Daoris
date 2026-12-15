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

/// Keep draft ownership across places, snapshot replacement and a temporary
/// permission prompt. The submitted draft and the current edit can differ.
export class Actions {
  private drafts = new Map<string, Draft>();
  private operations = new Map<string, Operation>();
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
    if (Object.keys(patch).some(key => key !== "text")) this.operations.delete(row + "/preview");
    this.paint();
  }
  operation(row: string, verb: string) { return this.operations.get(row + "/" + verb); }
  busy(row: string, verb: string) {
    const action = this.operation(row, verb);
    return !!action && !action.reply;
  }
  async run(row: string, version: number, verb: string, payload?: unknown) {
    if (this.busy(row, verb)) return;
    const draft = this.draft(row);
    const writing = verb === "start" || verb === "send";
    const prior = this.operation(row, verb);
    if (prior?.reply?.retryable && (prior.draft === draft || !writing && verb !== "preview") && verb !== "answer")
      return this.retry(row, verb);
    const request = { row, version, verb, payload: payload ?? (writing || verb === "preview" ? draft : undefined),
      operationId: crypto.randomUUID() };
    return this.submit({ request, draft });
  }
  async retry(row: string, verb: string) {
    const prior = this.operation(row, verb);
    if (prior?.reply?.retryable) await this.submit({ request: prior.request, draft: prior.draft });
  }
  private async submit(operation: Operation) {
    const { request, draft } = operation;
    const { row, verb } = request;
    const key = row + "/" + verb;
    this.operations.delete(key);
    this.operations.set(key, operation);
    this.paint();
    let reply: PressReply;
    try { reply = await this.invoke(request); }
    catch {
      reply = { refusal: { words: { key: "views.unavailable" } }, retryable: verb !== "answer" };
    }
    if (this.operations.get(key) !== operation) return;
    operation.reply = reply;
    if (!reply.refusal) {
      if (reply.folder) this.drafts.set(row, { ...this.draft(row), folder: reply.folder });
      if ((verb === "send" || verb === "start") && draft === this.draft(row))
        this.drafts.set(row, { ...draft, text: "" });
      if (reply.session) this.started("session/" + reply.session);
      // Keep the most recently pressed success in each region. A late
      // acknowledgement must not displace it. Refusals retain their own Retry.
      for (const group of [["stop", "resume"], ["interrupt", "send"]]) {
        if (!group.includes(verb)) continue;
        let previous: string | undefined;
        for (const [id, other] of this.operations) {
          if (other.request.row !== row || !group.includes(other.request.verb) || !other.reply?.outcome) continue;
          if (previous) this.operations.delete(previous);
          previous = id;
        }
      }
    }
    this.paint();
  }
}
