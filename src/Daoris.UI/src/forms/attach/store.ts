import { useEffect, useInsertionEffect, useState, useSyncExternalStore } from "react";
import { unfoldFiles } from "../../files/drag.ts";
import { inferKind, refusalOf, uniqueName } from "../../files/format.ts";
import type { FileKind } from "../../files/types.ts";
import { reasonOf } from "../../foundation/utils.ts";
import { countText, formatBytes, moveItem, newId } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import type { Words } from "../core/words.tsx";

/** waiting 排队，uploading 正在传，paused 暂停，ready 可用，failed 失败 */
export type AttachmentState = "waiting" | "uploading" | "paused" | "ready" | "failed";

export interface Attachment {
  id: string;
  name: string;
  size: number;
  type: string;
  kind: FileKind;
  file?: Blob;
  /** 文本类附件的内容，可以就地编辑 */
  text?: string;
  /** 能直接显示的地址：预览图 */
  url?: string;
  caption?: string;
  state: AttachmentState;
  /** 0 到 1；还不知道多少时是 null */
  progress: number | null;
  problem?: string;
  /** 上传之后对方给的编号或地址 */
  remote?: string;
}

export interface AttachmentRules {
  /** 与 input 的 accept 写法一样：".pdf,image/*" */
  accept?: string;
  /** 单个最多多少字节 */
  maxSize?: number;
  maxCount?: number;
  /** 空文件默认不收 */
  allowEmpty?: boolean;
}

export type Upload = (
  item: Attachment, context: { signal: AbortSignal; onProgress: (part: number) => void },
) => Promise<{ remote?: string; url?: string } | void>;

export interface AttachmentOptions extends AttachmentRules {
  initial?: readonly Attachment[];
  /** 不给就不上传，加进来立即可用 */
  upload?: Upload;
  /** 同时传几个 */
  parallel?: number;
  onChange?: (items: readonly Attachment[]) => void;
}

/** 能当文字读出来改的：文本、代码，还有逗号或制表符分隔的表。 */
const readable = ({ kind, name }: Pick<Attachment, "kind" | "name">) => kind === "text" || kind === "code" || /\.[ct]sv$/i.test(name);

export interface AttachmentsState {
  items: readonly Attachment[];
  /** 这一次没收下的，和原因 */
  refused: readonly string[];
  /** 刚移除的一个，还能放回来 */
  removed: { item: Attachment; at: number } | null;
}

/** 附件清单与上传队列。界面只读 state，改动都走这里的方法。 */
export class AttachmentStore {
  options: AttachmentOptions;
  words: Words;
  state: AttachmentsState;
  private readonly listeners = new Set<() => void>();
  private readonly runs = new Map<string, AbortController>();
  private readonly urls = new Map<string, string>();
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor(options: AttachmentOptions, words: Words) {
    this.options = options;
    this.words = words;
    this.state = { items: options.initial ?? [], refused: [], removed: null };
  }

  readonly subscribe = (listener: () => void): (() => void) => {
    this.listeners.add(listener);
    return () => this.listeners.delete(listener);
  };
  readonly snapshot = (): AttachmentsState => this.state;

  private put(change: Partial<AttachmentsState>): void {
    const { items } = this.state;
    this.state = { ...this.state, ...change };
    for (const listener of [...this.listeners]) listener();
    if (items !== this.state.items) this.options.onChange?.(this.state.items);
  }

  private patch(id: string, change: Partial<Attachment>): void {
    this.put({ items: this.state.items.map((item) => (item.id === id ? { ...item, ...change } : item)) });
  }

  get busy(): boolean {
    return this.state.items.some((item) => item.state === "waiting" || item.state === "uploading");
  }

  get full(): boolean {
    return this.state.items.length >= (this.options.maxCount ?? Infinity);
  }

  private preview(id: string, file: Blob): string {
    const old = this.urls.get(id);
    if (old) URL.revokeObjectURL(old);
    const url = URL.createObjectURL(file);
    this.urls.set(id, url);
    return url;
  }

  /** 收下拖来或粘贴来的，文件夹连里面的文件一起收。 */
  async receive(data: DataTransfer, source: "paste" | "drop"): Promise<void> {
    const files = await unfoldFiles(data);
    if (files.length) this.add(files, source);
  }

  /** 这份内容为什么不收，写成给人看的话；能收返回 null。 */
  private refuse(file: Blob, name: string, allowEmpty = this.options.allowEmpty): string | null {
    const { accept, maxSize } = this.options;
    switch (refusalOf({ name, type: file.type, size: file.size }, { accept, maxSize, allowEmpty })) {
      case "type": return this.words.wrongType(name);
      case "empty": return this.words.emptyFile(name);
      case "size": return this.words.tooLarge(name, formatBytes(maxSize));
      default: return null;
    }
  }

  add(files: Iterable<File>, source: "pick" | "paste" | "drop" = "pick"): Attachment[] {
    const { maxCount = Infinity } = this.options;
    const { words } = this;
    const refused: string[] = [];
    const items = [...this.state.items];
    const made: Attachment[] = [];
    let overflow = false;
    for (const file of files) {
      // 剪贴板里的图片都叫 image.png，给个看得懂的名字
      const pasted = source === "paste" && /^image\.\w+$/.test(file.name);
      const wanted = pasted ? `${words.picture} ${new Date().toTimeString().slice(0, 8).replace(/:/g, "-")}${file.name.slice(5)}` : file.name;
      const twin = items.find((item) => item.file instanceof File && item.size === file.size && item.file.name === file.name && item.file.lastModified === file.lastModified);
      const why = this.refuse(file, file.name);
      if (items.length >= maxCount) overflow = true;
      else if (why) refused.push(why);
      else if (twin && !pasted) refused.push(words.repeatedFile(file.name));
      else {
        const id = newId("a");
        const kind = inferKind(file.name, file.type);
        const item: Attachment = {
          id, kind, file, name: uniqueName(wanted, items.map((one) => one.name)), size: file.size, type: file.type,
          url: kind === "image" ? this.preview(id, file) : undefined,
          state: this.options.upload ? "waiting" : "ready", progress: null,
        };
        items.push(item);
        made.push(item);
      }
    }
    if (overflow) refused.push(words.tooMany(maxCount));
    this.put({ items: made.length ? items : this.state.items, refused });
    this.pump();
    for (const item of made) {
      // 小的文本读进来，才能预览和编辑
      if (readable(item) && item.size < 512 * 1024) {
        void item.file!.text().then((text) => this.patch(item.id, { text }), () => undefined);
      }
    }
    return made;
  }

  /** 把一段长文字当附件收下 */
  addText(text: string, name?: string): Attachment | null {
    const label = name ?? `${this.words.pastedText}.txt`;
    const file = new File([text], label, { type: "text/plain", lastModified: Date.now() });
    const [item] = this.add([file], "paste");
    if (item) this.patch(item.id, { text });
    return item ?? null;
  }

  remove(id: string): void {
    const at = this.state.items.findIndex((item) => item.id === id);
    const item = this.state.items[at];
    if (!item) return;
    this.runs.get(id)?.abort();
    this.forget();
    this.put({ items: this.state.items.filter((one) => one.id !== id), removed: { item, at } });
    this.timer = setTimeout(() => {
      this.forget();
      this.put({ removed: null });
    }, 8000);
    this.pump();
  }

  /** 放回刚移除的那个；没传完的重新排队 */
  restore(): void {
    const { removed, items } = this.state;
    if (!removed) return;
    clearTimeout(this.timer);
    const item = removed.item.state === "uploading" ? { ...removed.item, state: "waiting" as const, progress: null } : removed.item;
    this.put({ items: [...items.slice(0, removed.at), item, ...items.slice(removed.at)], removed: null });
    this.pump();
  }

  /** 不再等撤销：释放预览占的内存 */
  private forget(): void {
    clearTimeout(this.timer);
    const id = this.state.removed?.item.id;
    const url = id && this.urls.get(id);
    if (id && url) {
      URL.revokeObjectURL(url);
      this.urls.delete(id);
    }
  }

  dismiss(): void {
    this.put({ refused: [] });
  }

  rename(id: string, name: string): void {
    const others = this.state.items.filter((item) => item.id !== id).map((item) => item.name);
    if (name.trim()) this.patch(id, { name: uniqueName(name.trim(), others) });
  }

  caption(id: string, caption: string): void {
    this.patch(id, { caption });
  }

  move(from: number, to: number): void {
    this.put({ items: moveItem(this.state.items, from, to) });
  }

  /** 换成另一份内容：重新选的文件，或编辑后的图片。名字、说明和位置不变。 */
  replace(id: string, file: Blob, name?: string): void {
    const item = this.state.items.find((one) => one.id === id);
    if (!item) return;
    const label = name ?? item.name;
    const why = this.refuse(file, label, true);
    if (why) return this.put({ refused: [why] });
    this.runs.get(id)?.abort();
    const kind = inferKind(label, file.type);
    this.patch(id, {
      file, kind, name: label, size: file.size, type: file.type, text: undefined, remote: undefined, problem: undefined, progress: null,
      url: kind === "image" ? this.preview(id, file) : undefined, state: this.options.upload ? "waiting" : "ready",
    });
    this.pump();
    if (readable({ kind, name: label })) void file.text().then((text) => this.patch(id, { text }), () => undefined);
  }

  setText(id: string, text: string): void {
    const item = this.state.items.find((one) => one.id === id);
    if (!item || item.text === text) return;
    const type = item.type || "text/plain";
    this.replace(id, new File([text], item.name, { type }));
    this.patch(id, { text });
  }

  retry(id: string): void {
    this.patch(id, { state: "waiting", problem: undefined, progress: null });
    this.pump();
  }

  pause(id: string): void {
    this.runs.get(id)?.abort();
    this.patch(id, { state: "paused" });
    this.pump();
  }

  /** 交出全部附件并清空。预览地址一并交出去，由接手的一方释放（URL.revokeObjectURL）。 */
  take(): readonly Attachment[] {
    const { items } = this.state;
    this.forget();
    for (const item of items) this.urls.delete(item.id);
    this.put({ items: [], refused: [], removed: null });
    return items;
  }

  /** 把交出去的放回最前面：发送没有成功时 */
  giveBack(items: readonly Attachment[]): void {
    for (const item of items) if (item.url?.startsWith("blob:")) this.urls.set(item.id, item.url);
    this.put({ items: [...items, ...this.state.items] });
    this.pump();
  }

  clear(): void {
    for (const run of this.runs.values()) run.abort();
    this.forget();
    this.release();
    this.put({ items: [], refused: [], removed: null });
  }

  private pump(): void {
    const { upload, parallel = 3 } = this.options;
    if (!upload) return;
    let free = parallel - this.state.items.filter((item) => item.state === "uploading").length;
    for (const item of this.state.items) {
      if (free <= 0) break;
      if (item.state !== "waiting") continue;
      free -= 1;
      void this.send(item, upload);
    }
  }

  private async send(item: Attachment, upload: Upload): Promise<void> {
    const run = new AbortController();
    this.runs.set(item.id, run);
    this.patch(item.id, { state: "uploading", progress: null });
    let shown = 0;
    try {
      const answer = await upload(item, {
        signal: run.signal,
        onProgress: (part) => {
          // 每走百分之一才重画一次，也不倒退
          if (run.signal.aborted || (part < 1 && part - shown < 0.01)) return;
          shown = part;
          this.patch(item.id, { progress: Math.min(1, part) });
        },
      });
      if (run.signal.aborted) return;
      this.patch(item.id, { state: "ready", progress: 1, ...(answer?.remote ? { remote: answer.remote } : {}), ...(answer?.url ? { url: answer.url } : {}) });
    } catch (reason) {
      if (run.signal.aborted) return;
      this.patch(item.id, { state: "failed", progress: null, problem: reasonOf(reason, this.words.uploadFailed) });
    } finally {
      if (this.runs.get(item.id) === run) this.runs.delete(item.id);
      this.pump();
    }
  }

  release(): void {
    for (const url of this.urls.values()) URL.revokeObjectURL(url);
    this.urls.clear();
  }

  dispose(): void {
    clearTimeout(this.timer);
    for (const run of this.runs.values()) run.abort();
    this.release();
  }
}

export function useAttachments(options: AttachmentOptions = {}): AttachmentStore {
  const words = useWords();
  const [store] = useState(() => new AttachmentStore(options, words));
  useInsertionEffect(() => {
    store.options = options;
    store.words = words;
  });
  useEffect(() => {
    alive.add(store);
    return () => {
      alive.delete(store);
      // 开发时 React 会拆装一遍，真的走了才释放
      setTimeout(() => {
        if (!alive.has(store)) store.dispose();
      }, 0);
    };
  }, [store]);
  useSyncExternalStore(store.subscribe, store.snapshot, store.snapshot);
  return store;
}

const alive = new WeakSet<AttachmentStore>();

export function linesOf(text: string): number {
  return text ? text.split("\n").length : 0;
}

export const longText = (text: string, limit: number): boolean => text.length > limit && countText(text) > limit;
