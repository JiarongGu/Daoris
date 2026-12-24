import { fileItems, isOutsideDrag, readOutsideFiles } from "../base.ts";
import type { DropKind, DroppedStuff, SourceApp } from "../types.ts";

/** 从组件库自己的应用列表里拖出来时用的类型。 */
export const APP_DRAG_TYPE = "application/x-daoris-app";

/* 拖动途中浏览器不让读数据，图标也不能写成文字，所以把正在拖的应用记在这里。 */
let carried: SourceApp | null = null;

/** 在 dragstart 里调用。拖动结束后自己清掉。 */
export function beginAppDrag(data: DataTransfer, app: SourceApp): void {
  carried = app;
  data.effectAllowed = "copyLink";
  data.setData(APP_DRAG_TYPE, app.id);
  data.setData("text/plain", app.title ? `${app.name} · ${app.title}` : app.name);
  // drop 要先读完，晚一拍再清。
  window.addEventListener("dragend", () => setTimeout(() => { carried = null; }, 0), { once: true, capture: true });
}

/** 途中只看得到类型，看不到内容。不是要收的东西返回 undefined。 */
export function glanceDrop(data: DataTransfer): { kind: DropKind; count?: number; name?: string } | undefined {
  if (data.types.includes(APP_DRAG_TYPE)) return { kind: "app", ...(carried ? { name: carried.name } : {}) };
  if (isOutsideDrag(data)) {
    const count = fileItems(data).length;
    return { kind: "files", ...(count ? { count } : {}) };
  }
  if (data.types.includes("text/uri-list")) return { kind: "link" };
  return data.types.includes("text/plain") ? { kind: "text" } : undefined;
}

export function readDrop(data: DataTransfer): DroppedStuff {
  if (data.types.includes(APP_DRAG_TYPE)) return { apps: carried ? [carried] : [], files: [], folders: [] };
  const { files, folders } = readOutsideFiles(data);
  const stuff: DroppedStuff = { apps: [], files, folders };
  if (files.length + folders.length > 0) return stuff;
  // uri-list 里井号开头的是注释。
  const link = data.getData("text/uri-list").split(/\r?\n/u).find((line) => line && !line.startsWith("#"));
  if (link) stuff.link = link;
  else if (data.getData("text/plain")) stuff.text = data.getData("text/plain");
  return stuff;
}
