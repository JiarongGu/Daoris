/** 把一批路径排成目录树；只有一个孩子的目录并成一行。 */
import type { FileChange } from "./diff.ts";

export type ChangeNode =
  | { kind: "folder"; key: string; name: string; depth: number; files: FileChange[] }
  | { kind: "file"; key: string; name: string; depth: number; file: FileChange; folder: string };

interface Branch { folders: Map<string, Branch>; files: FileChange[] }

const compare = (a: string, b: string) => a.localeCompare(b, undefined, { numeric: true });

function filesOf(branch: Branch): FileChange[] {
  return [...[...branch.folders.values()].flatMap(filesOf), ...branch.files];
}

export function changeTree(files: readonly FileChange[], closed: ReadonlySet<string>): ChangeNode[] {
  const root: Branch = { folders: new Map(), files: [] };
  for (const file of files) {
    let at = root;
    const parts = file.path.split(/[\\/]/);
    for (const part of parts.slice(0, -1)) {
      let next = at.folders.get(part);
      if (!next) at.folders.set(part, next = { folders: new Map(), files: [] });
      at = next;
    }
    at.files.push(file);
  }
  const nodes: ChangeNode[] = [];
  const walk = (branch: Branch, depth: number, path: string) => {
    for (const [part, first] of [...branch.folders].sort((a, b) => compare(a[0], b[0]))) {
      let name = part;
      let inner = first;
      while (!inner.files.length && inner.folders.size === 1) {
        const [[next, only]] = inner.folders;
        name += `/${next}`;
        inner = only;
      }
      const key = path + name;
      nodes.push({ kind: "folder", key: `${key}/`, name, depth, files: filesOf(inner) });
      if (!closed.has(`${key}/`)) walk(inner, depth + 1, `${key}/`);
    }
    for (const file of [...branch.files].sort((a, b) => compare(a.path, b.path))) {
      nodes.push({ kind: "file", key: file.id, name: file.path.split(/[\\/]/).pop()!, depth, file, folder: path });
    }
  };
  walk(root, 0, "");
  return nodes;
}

/** 树里从上到下的文件顺序，连着看时照这个排。 */
export function treeOrder(files: readonly FileChange[]): FileChange[] {
  return changeTree(files, new Set()).flatMap((node) => node.kind === "file" ? [node.file] : []);
}
