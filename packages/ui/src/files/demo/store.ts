import { useCallback, useMemo, useRef, useState } from "react";
import { kindOf, uniqueName } from "../index.ts";
import type { VersionAuthor, FileEntry, FileOperation, OperationType, PathSegment } from "../index.ts";
import { people, root, shelf } from "./sample.ts";
import type { Item } from "./sample.ts";

/** 一处改动：改之前什么样，改之后什么样。撤销和重做就是把其中一边写回去。 */
interface Change {
  id: string;
  before: Partial<Item>;
  after: Partial<Item>;
}

interface Entry {
  operation: FileOperation;
  /** 新增的项目也写成改动：撤销时标成不在，重做还能回来。 */
  changes: readonly Change[];
}

const apply = (items: readonly Item[], changes: readonly Change[], side: "before" | "after") => {
  const byId = new Map(changes.map((change) => [change.id, change[side]]));
  return items.map((item) => {
    const patch = byId.get(item.id);
    return patch ? { ...item, ...patch } : item;
  });
};

/** 示例用的内存文件架。真的应用换成自己的存取，组件不用变。 */
export function useShelf() {
  const [items, setItems] = useState<readonly Item[]>(shelf);
  const [log, setLog] = useState<readonly Entry[]>([]);
  const serial = useRef(0);
  const fresh = useCallback((prefix: string) => `${prefix}-${(serial.current += 1)}`, []);

  const alive = useMemo(() => items.filter((item) => !item.trashed), [items]);
  const byId = useMemo(() => new Map(alive.map((item) => [item.id, item])), [alive]);
  const childrenOf = useCallback(
    (parentId: string | null): FileEntry[] =>
      alive
        .filter((item) => item.parentId === (parentId === root.id ? null : parentId))
        .map((item) => (kindOf(item) === "folder" ? { ...item, count: alive.filter((other) => other.parentId === item.id).length } : item)),
    [alive],
  );
  const pathTo = useCallback(
    (id: string): PathSegment[] => {
      const path: PathSegment[] = [];
      for (let at = byId.get(id); at; at = at.parentId === null ? undefined : byId.get(at.parentId)) {
        const { parentId } = at;
        const siblings = alive.filter((other) => other.parentId === parentId && kindOf(other) === "folder").map(({ id: one, name }) => ({ id: one, name }));
        path.unshift({ id: at.id, name: at.name, siblings: siblings.length > 1 ? siblings : [], locked: at.locked });
      }
      return [root, ...path];
    },
    [alive, byId],
  );

  const commit = (type: OperationType, changes: readonly Change[], about: Partial<FileOperation>, added: readonly Item[] = [], by: VersionAuthor = people.man) => {
    const next = apply([...items, ...added], changes, "after");
    const names = new Map(next.map((item) => [item.id, item]));
    const targets = changes.flatMap(({ id }) => {
      const item = names.get(id);
      return item ? [{ id, name: item.name, kind: kindOf(item) }] : [];
    });
    const operation: FileOperation = { id: fresh("op"), type, at: Date.now(), by, targets, state: "done", ...about };
    setItems(next);
    setLog((before) => [{ operation, changes }, ...before]);
    return operation;
  };

  const nameOf = (id: string | null) => (id === null || id === root.id ? root.name : (items.find((item) => item.id === id)?.name ?? ""));
  const parent = (id: string | null) => (id === root.id ? null : id);

  return {
    items: alive,
    byId,
    childrenOf,
    pathTo,
    nameOf,
    operations: log.map((entry) => entry.operation),
    rename: (id: string, name: string) => {
      const from = nameOf(id);
      return commit("rename", [{ id, before: { name: from }, after: { name, modifiedAt: Date.now() } }], { from, to: name });
    },
    move: (ids: readonly string[], targetId: string | null) => {
      const taken = childrenOf(targetId).map((entry) => entry.name);
      const changes = ids.flatMap((id): Change[] => {
        const item = byId.get(id);
        if (!item || item.parentId === parent(targetId)) return [];
        const name = uniqueName(item.name, taken);
        taken.push(name);
        return [{ id, before: { parentId: item.parentId, name: item.name }, after: { parentId: parent(targetId), name } }];
      });
      if (changes.length === 0) return null;
      return commit("move", changes, { from: nameOf(changes[0]?.before.parentId ?? null), to: nameOf(targetId) });
    },
    copy: (ids: readonly string[], targetId: string | null) => {
      const taken = childrenOf(targetId).map((entry) => entry.name);
      const added = ids.flatMap((id): Item[] => {
        const item = byId.get(id);
        if (!item) return [];
        const name = uniqueName(item.name, taken);
        taken.push(name);
        return [{ ...item, id: fresh("copy"), name, parentId: parent(targetId), locked: false, trashed: true }];
      });
      return commit("copy", added.map((item) => ({ id: item.id, before: { trashed: true }, after: { trashed: false } })), { to: nameOf(targetId) }, added);
    },
    remove: (ids: readonly string[]) => commit("delete", ids.map((id) => ({ id, before: { trashed: false }, after: { trashed: true } })), {}),
    create: (parentId: string | null, name: string) => {
      const item: Item = { id: fresh("folder"), name, kind: "folder", parentId: parent(parentId), modifiedAt: Date.now(), trashed: true };
      commit("create", [{ id: item.id, before: { trashed: true }, after: { trashed: false } }], {}, [item]);
      return item.id;
    },
    add: (files: readonly { name: string; size: number }[], parentId: string | null) => {
      const taken = childrenOf(parentId).map((entry) => entry.name);
      const added = files.map((file): Item => {
        const name = uniqueName(file.name, taken);
        taken.push(name);
        return { id: fresh("file"), name, size: file.size, parentId: parent(parentId), modifiedAt: Date.now(), createdAt: Date.now(), owner: people.man.name, trashed: true };
      });
      return commit("upload", added.map((item) => ({ id: item.id, before: { trashed: true }, after: { trashed: false } })), { to: nameOf(parentId) }, added);
    },
    /** 不进历史的小改动：收藏、备注。 */
    patch: (ids: readonly string[], change: (item: Item) => Partial<Item>) => setItems((before) => before.map((item) => (ids.includes(item.id) ? { ...item, ...change(item) } : item))),
    tag: (ids: readonly string[], change: (item: Item) => Partial<Item>) =>
      commit("tag", ids.flatMap((id): Change[] => {
        const item = byId.get(id);
        return item ? [{ id, before: { tags: item.tags }, after: change(item) }] : [];
      }), {}),
    turn: (ids: readonly string[], side: "before" | "after") => {
      /* 撤销从新到旧，重做从旧到新。 */
      const wanted = log.filter((entry) => ids.includes(entry.operation.id));
      const ordered = side === "before" ? wanted : [...wanted].reverse();
      setItems((before) => ordered.reduce((all, entry) => apply(all, entry.changes, side), before));
      setLog((before) => before.map((entry) => (ids.includes(entry.operation.id) ? { ...entry, operation: { ...entry.operation, state: side === "before" ? "undone" : "done" } } : entry)));
    },
  };
}

export type Shelf = ReturnType<typeof useShelf>;
