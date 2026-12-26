import { prefersStill } from "../../foundation/utils.ts";
import { moveItem, newId, sameValue } from "../core/base.ts";
import { readPath, within, writePath } from "./paths.ts";
import type { Path, PathValue, RulePath } from "./paths.ts";
import { isBlank } from "./rules.ts";
import type { Issue, Message, Rule, RuleResult } from "./rules.ts";

type Table<V> = Readonly<Record<string, V>>;

export interface FormState<T> {
  values: T;
  issues: Table<readonly Issue[]>;
  touched: Table<true>;
  /** 正在做异步检查的格子 */
  checking: Table<true>;
  dirty: boolean;
  submitting: boolean;
  /** 按过几次提交 */
  attempts: number;
  /** 提交没成功时的一句话 */
  failure: string | null;
  /** 最近一次成功提交之后还没有再改 */
  saved: boolean;
}

/** 提交返回它，就是没成功：issues 落到对应的格子上，message 显示在汇总里。 */
export interface FormFailure {
  message?: string;
  issues?: Record<string, string>;
}

export interface FormOptions<T> {
  initial: T;
  rules?: { [P in RulePath<T>]?: Rule<any, T> | readonly Rule<any, T>[] };
  /** 涉及几格的检查，返回“路径 → 说明” */
  check?: (values: T) => Record<string, string | null | undefined | false>;
  /** 改了左边，右边已经填过的也重新检查：{ password: ["confirm"] } */
  affects?: { [P in Path<T>]?: readonly Path<T>[] };
  submit?: (values: T, context: { signal: AbortSignal }) => void | FormFailure | Promise<void | FormFailure>;
  /** 异步规则等停笔多久再查，毫秒 */
  delay?: number;
}

/** 先放过，再及时：没填完不打扰；离开时检查；出过错的格子边改边查。 */
export class FormStore<T extends object> {
  options: FormOptions<T>;
  state: FormState<T>;
  /** 出错汇总用的字段名 */
  readonly labels = new Map<string, string>();
  root: HTMLElement | null = null;

  private base: T;
  private readonly listeners = new Set<() => void>();
  private readonly runs = new Map<string, AbortController>();
  private readonly timers = new Map<string, ReturnType<typeof setTimeout>>();
  private keys = new Map<string, string[]>();
  private sending: AbortController | null = null;

  constructor(options: FormOptions<T>) {
    this.options = options;
    this.base = options.initial;
    this.state = this.fresh(options.initial);
  }

  private fresh(values: T): FormState<T> {
    return { values, issues: {}, touched: {}, checking: {}, dirty: false, submitting: false, attempts: 0, failure: null, saved: false };
  }

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };

  private patch(change: Partial<FormState<T>>): void {
    this.state = { ...this.state, ...change };
    for (const listener of [...this.listeners]) listener();
  }

  get<P extends Path<T>>(path: P): PathValue<T, P> {
    return readPath(this.state.values, path) as PathValue<T, P>;
  }

  isDirty(path: string): boolean {
    return !sameValue(readPath(this.state.values, path), readPath(this.base, path));
  }

  set<P extends Path<T>>(path: P, value: PathValue<T, P>): void {
    this.write(path, value);
  }

  /** 路径不是字面量时用（列表里拼出来的路径） */
  write(path: string, value: unknown): void {
    const values = writePath(this.state.values, path, value);
    if (values === this.state.values) return;
    const before = this.options.check?.(this.state.values);
    this.patch({ values, dirty: !sameValue(values, this.base), saved: false, failure: null });
    const again = new Set([path]);
    for (const [from, to] of Object.entries(this.options.affects ?? {}) as [string, readonly string[]][]) {
      if (within(path, from) || within(from, path)) to.forEach((other) => again.add(other));
    }
    // 改了这一格，让别处的联合检查有了不同结论
    const after = this.options.check?.(values);
    for (const other of new Set([...Object.keys(before ?? {}), ...Object.keys(after ?? {})])) {
      if ((before?.[other] || null) !== (after?.[other] || null)) again.add(other);
    }
    for (const other of again) if (this.watching(other)) void this.examine(other, true);
  }

  /** 已经亮出来过的格子才边改边查 */
  private watching(path: string): boolean {
    const { touched, issues, attempts } = this.state;
    return attempts > 0 || path in touched || Boolean(issues[path]?.length);
  }

  /** 焦点离开这一格。只是路过、一个字没写的，不催。 */
  leave(path: string): void {
    if (path in this.state.touched) return;
    if (!this.isDirty(path) && this.state.attempts === 0 && isBlank(readPath(this.state.values, path))) return;
    this.patch({ touched: { ...this.state.touched, [path]: true } });
    void this.examine(path);
  }

  private rulesFor(path: string): readonly Rule<any, T>[] {
    const table = (this.options.rules ?? {}) as Record<string, Rule<any, T> | readonly Rule<any, T>[] | undefined>;
    const found = table[path] ?? table[path.replace(/\.\d+(?=\.|$)/g, ".*")];
    return !found ? [] : typeof found === "function" ? [found] : found;
  }

  /** 规则表里的路径摊开成实际的格子 */
  private targets(): string[] {
    const out: string[] = [];
    const walk = (done: string, rest: string[]): void => {
      const [key, ...more] = rest;
      if (key === undefined) {
        out.push(done);
        return;
      }
      const join = (part: string) => (done ? `${done}.${part}` : part);
      if (key !== "*") return walk(join(key), more);
      const list = readPath(this.state.values, done);
      if (Array.isArray(list)) list.forEach((_, at) => walk(join(String(at)), more));
    };
    for (const path of Object.keys(this.options.rules ?? {})) walk("", path.split("."));
    return [...new Set(out)];
  }

  private putIssues(path: string, issues: readonly Issue[]): void {
    const next: Record<string, readonly Issue[]> = { ...this.state.issues };
    if (issues.length) next[path] = issues;
    else delete next[path];
    if (!sameValue(next, this.state.issues)) this.patch({ issues: next });
  }

  private setChecking(path: string, on: boolean): void {
    if (path in this.state.checking === on) return;
    const next: Record<string, true> = { ...this.state.checking };
    if (on) next[path] = true;
    else delete next[path];
    this.patch({ checking: next });
  }

  /** 查一格。能马上知道的先说，异步的等前面都过了再查；中途又改了，旧的一次作废。 */
  async examine(path: string, wait = false): Promise<boolean> {
    this.runs.get(path)?.abort();
    clearTimeout(this.timers.get(path));
    const run = new AbortController();
    this.runs.set(path, run);
    const value = readPath(this.state.values, path);
    const context = { values: this.state.values, path, signal: run.signal };
    const found: Issue[] = [];
    const add = (result: RuleResult) => {
      if (result) found.push(typeof result === "object" ? result : { level: "error", message: result });
    };
    const failed = () => found.some((issue) => issue.level === "error");

    add(this.options.check?.(this.state.values)[path]);
    const later: Promise<RuleResult>[] = [];
    const slow: Rule<any, T>[] = [];
    for (const rule of this.rulesFor(path)) {
      if (failed()) break;
      if (slowRules.has(rule)) {
        slow.push(rule);
        continue;
      }
      const result = rule(value, context);
      if (result instanceof Promise) {
        slowRules.add(rule);
        // 等停笔的时候可能就作废了，先接住，结果照样在下面统一等
        result.catch(() => undefined);
        later.push(result);
      } else add(result);
    }
    if (failed() || (!later.length && !slow.length)) {
      if (failed()) run.abort();
      this.setChecking(path, false);
      this.putIssues(path, found);
      return !failed();
    }

    this.putIssues(path, found);
    this.setChecking(path, true);
    if (wait) {
      await new Promise<void>((resolve) => {
        this.timers.set(path, setTimeout(resolve, this.options.delay ?? 350));
        run.signal.addEventListener("abort", () => resolve(), { once: true });
      });
    }
    if (run.signal.aborted) return false;
    try {
      for (const result of await Promise.all([...later, ...slow.map((rule) => rule(value, context))])) add(result);
    } catch (reason) {
      if (run.signal.aborted) return false;
      found.push({ level: "error", message: reason instanceof Error ? reason.message : String(reason) });
    }
    if (run.signal.aborted) return false;
    this.setChecking(path, false);
    this.putIssues(path, found);
    return !failed();
  }

  async examineAll(): Promise<boolean> {
    const cross = Object.entries(this.options.check?.(this.state.values) ?? {}).filter(([, message]) => message).map(([path]) => path);
    const paths = [...new Set([...this.targets(), ...cross])];
    // 上一次提交留下的问题也一并重查，路径不在规则里的自然清掉
    const stale = Object.keys(this.state.issues).filter((path) => !paths.includes(path));
    const results = await Promise.all([...paths, ...stale].map((path) => this.examine(path)));
    return results.every(Boolean);
  }

  /** 当前的错误，按页面上的先后排 */
  errors(): { path: string; label: string; message: Message }[] {
    const places = new Map<string, number>();
    this.root?.querySelectorAll<HTMLElement>("[data-field-path]").forEach((node, at) => places.set(node.dataset.fieldPath!, at));
    return Object.entries(this.state.issues)
      .flatMap(([path, issues]) => {
        const first = issues.find((issue) => issue.level === "error");
        return first ? [{ path, label: this.labels.get(path) ?? "", message: first.message }] : [];
      })
      .sort((a, b) => (places.get(a.path) ?? 1e9) - (places.get(b.path) ?? 1e9));
  }

  focus(path: string): void {
    const field = [...(this.root?.querySelectorAll<HTMLElement>("[data-field-path]") ?? [])].find((node) => node.dataset.fieldPath === path);
    if (!field) return;
    field.scrollIntoView({ block: "center", behavior: prefersStill() ? "auto" : "smooth" });
    const body = field.querySelector(".du-forms-field-body") ?? field;
    const target = body.querySelector<HTMLElement>("[aria-invalid=true]:is(input,button,textarea,select,[tabindex],[contenteditable])")
      ?? body.querySelector<HTMLElement>("input:not([type=hidden]),textarea,button,select,[tabindex],[contenteditable=true]");
    target?.focus({ preventScroll: true });
  }

  async submit(): Promise<boolean> {
    if (this.state.submitting) return false;
    this.patch({ attempts: this.state.attempts + 1, failure: null, submitting: true });
    const sending = new AbortController();
    this.sending = sending;
    try {
      const fine = await this.examineAll();
      if (sending.signal.aborted) return false;
      if (!fine) {
        this.patch({ submitting: false });
        const first = this.errors()[0];
        if (first) this.focus(first.path);
        return false;
      }
      const values = this.state.values;
      const failure = await this.options.submit?.(values, { signal: sending.signal });
      if (sending.signal.aborted) return false;
      if (failure) {
        const issues: Record<string, readonly Issue[]> = { ...this.state.issues };
        for (const [path, message] of Object.entries(failure.issues ?? {})) issues[path] = [{ level: "error", message }];
        this.patch({ submitting: false, failure: failure.message ?? null, issues });
        const first = this.errors()[0];
        if (first) this.focus(first.path);
        return false;
      }
      // 等待期间又改过的部分仍算未保存
      this.base = values;
      const dirty = !sameValue(this.state.values, values);
      this.patch({ submitting: false, dirty, saved: !dirty, touched: {}, attempts: 0 });
      return true;
    } catch (reason) {
      if (sending.signal.aborted) return false;
      this.patch({ submitting: false, failure: reason instanceof Error ? reason.message : String(reason) });
      return false;
    }
  }

  /** 回到最初（或给定）的内容 */
  reset(values?: T): void {
    this.sending?.abort();
    for (const run of this.runs.values()) run.abort();
    for (const timer of this.timers.values()) clearTimeout(timer);
    this.runs.clear();
    this.timers.clear();
    this.keys.clear();
    if (values) this.base = values;
    this.state = this.fresh(this.base);
    this.patch({});
  }

  /** 列表每一项的稳定编号，拿来当 key；增删移动时跟着内容走 */
  keysOf(path: string): readonly string[] {
    const list = readPath(this.state.values, path);
    const length = Array.isArray(list) ? list.length : 0;
    const now = this.keys.get(path) ?? [];
    if (now.length === length) {
      if (!this.keys.has(path)) this.keys.set(path, now);
      return now;
    }
    const next = Array.from({ length }, (_, at) => now[at] ?? newId("k"));
    this.keys.set(path, next);
    return next;
  }

  insert(path: string, item: unknown, at?: number): void {
    const list = (readPath(this.state.values, path) as unknown[] | undefined) ?? [];
    const spot = at ?? list.length;
    this.rearrange(path, [...list.slice(0, spot), item, ...list.slice(spot)], (index) => (index >= spot ? index + 1 : index), (keys) => [
      ...keys.slice(0, spot), newId("k"), ...keys.slice(spot),
    ]);
  }

  removeAt(path: string, at: number): void {
    const list = (readPath(this.state.values, path) as unknown[] | undefined) ?? [];
    this.rearrange(path, list.filter((_, index) => index !== at), (index) => (index === at ? null : index > at ? index - 1 : index), (keys) =>
      keys.filter((_, index) => index !== at));
  }

  move(path: string, from: number, to: number): void {
    const list = (readPath(this.state.values, path) as unknown[] | undefined) ?? [];
    const order = moveItem(list.map((_, index) => index), from, to);
    this.rearrange(path, moveItem(list, from, to), (index) => order.indexOf(index), (keys) => moveItem(keys, from, to));
  }

  /** 列表换了次序，错误、填过的标记和内层列表的编号都跟着内容走 */
  private rearrange(path: string, list: unknown[], place: (index: number) => number | null, order: (keys: string[]) => string[]): void {
    const keys = order([...this.keysOf(path)]);
    const rename = (name: string): string | null => {
      if (!name.startsWith(`${path}.`)) return name;
      const [index, ...rest] = name.slice(path.length + 1).split(".");
      const next = place(Number(index));
      return next === null ? null : [path, next, ...rest].join(".");
    };
    const remap = <V,>(entries: Iterable<[string, V]>): [string, V][] =>
      [...entries].flatMap(([name, value]) => {
        const next = rename(name);
        return next === null ? [] : [[next, value] as [string, V]];
      });
    for (const [name, run] of this.runs) if (name.startsWith(`${path}.`)) run.abort();
    this.keys = new Map(remap(this.keys));
    this.keys.set(path, keys);
    const issues = Object.fromEntries(remap(Object.entries(this.state.issues)));
    const touched = Object.fromEntries(remap(Object.entries(this.state.touched)));
    this.state = { ...this.state, issues, touched, checking: {} };
    this.write(path, list);
  }
}

/** 返回过 Promise 的规则，下次就知道要等停笔再查。 */
const slowRules = new WeakSet<Rule<any, any>>();
