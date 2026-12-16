import { IpcErrorCodes, ShenoraError } from "@shenora/react";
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
type Operation = { request: PressRequest; reply?: PressReply; draft: Draft; destination?: string | null };

// A dialog may still be open, or its reply may have been lost. The host
// joins the same dialog or returns the choice already made for this key.
export function canRetry({ request, reply }: Operation) {
  return reply ? !!reply.refusal && reply.retryable : request.verb === "folder";
}

// Only presentation belongs here. Draw each offered act in its slot, without
// interpreting session state or deriving the availability of another act.
export function controls(row: Row) {
  const header: string[] = [], composer: string[] = [];
  for (const name of row.acts) (name === "send" || name === "interrupt" ? composer : header).push(name);
  return { header, composer };
}

export const askRow = (card: Permission) => "ask/" + card.seq;

export const unavailable = { words: { key: "views.unavailable" } };

// A bridge failure leaves the outcome unknown. Keep the diagnostic alongside
// the translated label and let Retry resubmit the original request unchanged.
function failedPress(verb: string, error: unknown): PressReply {
  const words = verb !== "preview" && error instanceof ShenoraError && error.code === IpcErrorCodes.timeout
    ? { key: "views.pressTimeout" }
    : unavailable.words;
  const text = error instanceof Error ? error.message
    : typeof error === "string" ? error : undefined;
  return {
    refusal: { words, text },
    retryable: true,
  };
}

// Retry keeps the original slot, payload and key while the act is offered.
class Presses {
  private verbs = new Map<string, Operation>();

  get(verb: string) { return this.verbs.get(verb); }
  retire(verb: string) { this.verbs.delete(verb); }

  begin(request: PressRequest, draft: Draft) {
    const operation: Operation = { request, draft };
    if (request.verb === "resume") this.retire("stop");
    if (request.verb === "stop") this.retire("resume");
    this.verbs.set(request.verb, operation);
    return operation;
  }

  retry(verb: string, id?: string) {
    const prior = this.get(verb);
    if (!prior || !canRetry(prior)) return;
    if (id !== undefined && prior.request.operationId !== id) return;
    // Keep the request but replace the attempt. A superseded invocation
    // can finish after its retry, even with the very same operation id.
    const next = { ...prior, reply: undefined };
    this.verbs.set(verb, next);
    return next;
  }

  // Feedback for a finished act describes the snapshot it came from.
  advance(row: Row | undefined) {
    for (const [verb, { request, reply, destination }] of this.verbs) {
      // A hand-back can hide Send before its reply settles the submitted edit.
      if (verb === "send" && !reply) continue;
      if (!row || row.kind === "session" && !row.acts.includes(verb) ||
          request.version < row.version && reply && !reply.retryable && !destination) this.retire(verb);
    }
    return this.verbs.size;
  }
}

/// Keep draft ownership across places, snapshot replacement and a temporary
/// permission prompt. The submitted draft and the current edit can differ.
export class Actions {
  private drafts = new Map<string, Draft>();
  private presses = new Map<string, Presses>();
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

  // Undefined awaits a Start reply. Null ends this operation's right to
  // navigate, even if a late reply or Retry supplies a session afterwards.
  leaveHome() {
    const press = this.operation("home", "start");
    if (press) press.destination = null;
  }
  takeDestination(rows: ReadonlyMap<string, Row>) {
    const press = this.operation("home", "start");
    if (!press?.destination || !rows.has(press.destination)) return;
    const place = press.destination;
    press.destination = null;
    return place;
  }

  // Only an answer spends a specific take. Its expiry ends the press.
  reconcile(rows?: ReadonlyMap<string, Row>, cards?: Permission[]) {
    const live = cards && new Map(cards.map(card => [askRow(card), card.version]));
    for (const [row, presses] of this.presses) {
      if (row.startsWith("ask/")) {
        if (live && live.get(row) !== presses.get("answer")?.request.version) this.presses.delete(row);
      } else if (rows) {
        const current = rows.get(row === "home" ? "place/home" : row);
        if ((current || row !== "home") && !presses.advance(current)) this.presses.delete(row);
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
    if (!current) this.presses.set(row, current = new Presses());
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
    if (this.operation(row, verb) !== operation) return;
    operation.reply = reply;
    if (reply.refusal) return;
    if (verb === "folder" && reply.folder) {
      this.drafts.set(row, { ...this.draft(row), folder: reply.folder });
    }

    if (verb !== "start" && verb !== "send") return;

    // An edit while this call was pending belongs to the next press.
    if (draft === this.draft(row)) this.drafts.set(row, { ...draft, text: "" });
    if (verb === "start" && reply.session && operation.destination !== null) {
      operation.destination = "session/" + reply.session;
      this.started(operation.destination);
    }
  }

  private async submit(operation: Operation) {
    const { request } = operation;
    this.paint();
    let reply: PressReply;
    try { reply = await this.invoke(request); }
    catch (error) { reply = failedPress(request.verb, error); }
    this.completed(operation, reply);
    this.paint();
  }
}
