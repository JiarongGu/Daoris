import { useSyncExternalStore } from "react";
import type { FileEntry, OutsideFiles } from "./types.ts";

/** 组件之间拖动时使用的数据类型。应用自己的落点也可以认它。 */
export const FILE_DRAG_TYPE = "application/x-daoris-files";

export interface FileDrag {
  ids: readonly string[];
  entries: readonly FileEntry[];
  /** 从哪个组件拖出来的，用来区分移动和排序。 */
  origin: string;
}

/*
  拖动途中浏览器不让读数据，只给类型。落点要在途中就判断能不能放，
  所以把正在拖的东西记在这里，目录树、路径和文件格看到的是同一份。
*/
let current: FileDrag | null = null;
/* 画面上看到的那一份，比 current 晚一拍。 */
let shown: FileDrag | null = null;
const listeners = new Set<() => void>();

function publish() {
  if (shown === current) return;
  shown = current;
  for (const listener of listeners) listener();
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  return () => {
    listeners.delete(listener);
  };
}

function finish() {
  window.removeEventListener("dragend", finish, true);
  window.removeEventListener("drop", finishSoon, true);
  window.removeEventListener("pointermove", finishWhenReleased, true);
  current = null;
  publish();
}

/* 落点自己的 drop 处理先读完，再清掉。 */
function finishSoon() {
  setTimeout(finish, 0);
}

/* 途中换了文件夹，被拖的元素会离开页面，dragend 就不会来。拖动结束后的第一次移动能补上。 */
function finishWhenReleased(event: PointerEvent) {
  if (event.buttons === 0) finish();
}

export function beginFileDrag(data: DataTransfer, drag: FileDrag): void {
  data.effectAllowed = "copyMove";
  data.setData(FILE_DRAG_TYPE, JSON.stringify({ ids: drag.ids, origin: drag.origin }));
  data.setData("text/plain", drag.entries.map((entry) => entry.name).join("\n"));
  window.addEventListener("dragend", finish, true);
  window.addEventListener("drop", finishSoon, true);
  window.addEventListener("pointermove", finishWhenReleased, true);
  current = drag;
  /* 晚一拍再通知：在 dragstart 里立刻改页面，有的浏览器会取消这次拖动。 */
  setTimeout(publish, 0);
}

export function readFileDrag(): FileDrag | null {
  return current;
}

/** 现在有没有文件正在被拖。没有就是 null。 */
export function useFileDrag(): FileDrag | null {
  return useSyncExternalStore(
    subscribe,
    () => shown,
    () => null,
  );
}

/** 这次拖动是不是从系统文件夹来的。 */
export function isOutsideDrag(data: DataTransfer): boolean {
  return data.types.includes("Files") && !data.types.includes(FILE_DRAG_TYPE);
}

/** 里面的文件项。拖动途中就能数个数、看类型，名字和内容要放下才看得到。 */
export const fileItems = (data: DataTransfer): DataTransferItem[] => Array.from(data.items).filter((item) => item.kind === "file");

const isFolder = (entry: FileSystemEntry | null): entry is FileSystemDirectoryEntry => entry?.isDirectory === true;

/* 等过一次之后就读不到 items 了，所以先把每一项都拿到手。 */
const outsideItems = (data: DataTransfer) =>
  fileItems(data).map((item) => ({ entry: typeof item.webkitGetAsEntry === "function" ? item.webkitGetAsEntry() : null, file: item.getAsFile() }));

/** 取出拖进来或粘贴进来的文件。文件夹只报名字，不往里走。 */
export function readOutsideFiles(data: DataTransfer): OutsideFiles {
  const files: File[] = [];
  const folders: string[] = [];
  for (const { entry, file } of outsideItems(data)) {
    if (isFolder(entry)) folders.push(entry.name);
    else if (file) files.push(file);
  }
  return { files, folders };
}

async function unfold(folder: FileSystemDirectoryEntry, files: File[], most: number): Promise<void> {
  const reader = folder.createReader();
  /* 一次最多给一百个，要读到空为止。 */
  for (;;) {
    const part = await new Promise<FileSystemEntry[]>((resolve) => reader.readEntries(resolve, () => resolve([])));
    if (part.length === 0) return;
    for (const entry of part) {
      if (files.length >= most) return;
      if (isFolder(entry)) await unfold(entry, files, most);
      else {
        const file = await new Promise<File | null>((resolve) => (entry as FileSystemFileEntry).file(resolve, () => resolve(null)));
        if (file) files.push(file);
      }
    }
  }
}

/** 同 readOutsideFiles，但把文件夹里的文件也取出来。凑满 most 个就不再往文件夹里找。 */
export async function unfoldFiles(data: DataTransfer, most = 500): Promise<File[]> {
  const files: File[] = [];
  for (const { entry, file } of outsideItems(data)) {
    if (isFolder(entry)) await unfold(entry, files, most);
    else if (file) files.push(file);
  }
  return files;
}

/** 按着复制键没有。Windows 上是 Ctrl，Mac 上是 Option。 */
export function wantsCopy(event: { ctrlKey: boolean; altKey: boolean }): boolean {
  return event.ctrlKey || event.altKey;
}

/** 鼠标下跟着走的那一小叠。画在 host 里，所以颜色跟着主题。 */
export function setFileDragImage(data: DataTransfer, host: HTMLElement, entries: readonly FileEntry[]): void {
  const card = document.createElement("div");
  card.className = "du-files-dragcard";
  if (entries.length > 1) card.dataset.stack = entries.length > 2 ? "3" : "2";
  const name = document.createElement("span");
  name.className = "du-files-dragcard-name";
  name.textContent = entries[0]?.name ?? "";
  card.append(name);
  if (entries.length > 1) {
    const count = document.createElement("span");
    count.className = "du-files-dragcard-count";
    count.textContent = String(entries.length);
    card.append(count);
  }
  host.append(card);
  data.setDragImage(card, -14, -10);
  setTimeout(() => card.remove(), 0);
}
