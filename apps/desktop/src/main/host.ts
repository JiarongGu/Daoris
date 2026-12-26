// The host beside the window: a process of its own, spoken to over its standard input and output. It is there as long as the
// window is. How it is kept follows the desktop of DeepSeek harness: one attempt at a time, and a state the page can show.
import { spawn, type ChildProcess } from "node:child_process";
import { JsonRpcLineTransport } from "@daoris/refs/deepseek-harness";
import type { HostState } from "../bridge.ts";

/** The host gives itself 15 seconds to save and 2 to let its programs end. */
const LEAVING = 20_000;
/** As much of what it last said as tells why it went. */
const LAST_WORDS = 4_000;

type Options = { node: string; entry: string; data: string; onNotice(name: string, params: object): void; onState(state: HostState): void };

export class Host {
  #options: Options;
  #state: HostState = { phase: "starting" };
  #child: ChildProcess | undefined;
  #line: JsonRpcLineTransport | undefined;
  #ready = Promise.withResolvers<void>();
  #left: Promise<void> = Promise.resolve();
  #closing = false;

  constructor(options: Options) {
    this.#options = options;
    this.#start();
  }

  get state() { return this.#state; }

  async call(name: string, params: object): Promise<unknown> {
    await this.#ready.promise;
    return this.#line!.request(name, params);
  }

  /** Another one, once the one before is gone. */
  async restart() {
    if (this.#state.phase !== "gone") return;
    this.#ready = Promise.withResolvers();
    this.#say({ phase: "starting" });
    await this.#left;
    this.#start();
  }

  /** Its input closing tells it to save and go. */
  async close() {
    this.#closing = true;
    this.#child?.stdin?.end();
    const late = setTimeout(() => this.#child?.kill(), LEAVING);
    await this.#left;
    clearTimeout(late);
  }

  #say(state: HostState) {
    this.#state = state;
    if (!this.#closing) this.#options.onState(state);
  }

  #start() {
    const { node, entry, data, onNotice } = this.#options, ready = this.#ready;
    // Whoever calls hears of it. Nobody has to.
    ready.promise.catch(() => {});
    const child = this.#child = spawn(node, [entry, "--data", data], { stdio: "pipe", windowsHide: true });
    let last = "";
    child.stderr.setEncoding("utf8").on("data", (said: string) => {
      process.stderr.write(said);
      last = (last + said).slice(-LAST_WORDS);
    });
    // It may go while something is being said to it. That it went is told below.
    child.stdin.on("error", () => {});
    const line = this.#line = new JsonRpcLineTransport(child.stdout, child.stdin);
    line.onNotification((name, params) => {
      if (name === "ready") {
        ready.resolve();
        this.#say({ phase: "ready" });
      } else onNotice(name, params);
    });
    line.start();
    this.#left = new Promise(resolve => {
      const gone = (why: string) => {
        ready.reject(new Error(why));
        resolve();
        this.#say({ phase: "gone", why });
      };
      child.once("error", error => gone(error.message));
      child.once("close", code => gone(last.trim() || `${code}`));
    });
  }
}
