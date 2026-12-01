import type { AnswerMsg, FromHost, RefusalMsg, ToHost } from "../gen/contract.ts";
import type { Store } from "./store.ts";

declare const chrome: { webview: { postMessage(message: unknown): void; addEventListener(type: "message", listener: (event: { data: unknown }) => void): void } };

export type Reply = AnswerMsg | RefusalMsg;

/// The page's one line to the host: the messages of the shell's web view, in and out. It keeps no rows (the store does) and judges nothing.
export class Connection {
  private n = 0;
  private waiting = new Map<number, (reply: Reply) => void>();

  constructor(private store: Store) {
    chrome.webview.addEventListener("message", (event) => this.receive(event.data as FromHost));
  }

  private send(message: ToHost): void {
    chrome.webview.postMessage(message);
  }

  open(place: string): void {
    this.send({ type: "open", place });
  }

  /// A press on a row's act, with the version shown; resolves with the host's answer or refusal.
  press(row: string, verb: string, version: number): Promise<Reply> {
    const n = ++this.n;
    return new Promise((resolve) => {
      this.waiting.set(n, resolve);
      this.send({ type: "press", n, row, verb, version });
    });
  }

  private receive(message: FromHost): void {
    switch (message.type) {
      case "snapshot":
        this.store.snapshot(message.place, message.seq, message.rows);
        break;
      case "change":
        if (!this.store.change(message.seq, message.upsert, message.remove)) this.open(this.store.place);   // a gap: the place again, whole
        break;
      case "answer":
      case "refusal":
        this.waiting.get(message.n)?.(message);
        this.waiting.delete(message.n);
        break;
    }
  }
}
