import { useState } from "react";
import { Icon } from "../../foundation/icon.tsx";
import { Button } from "../../foundation/button.tsx";
import { FilePicker, kindOf } from "../index.ts";
import type { FileFilter, FilePickerMode, FilePickerResult } from "../index.ts";
import { root } from "./sample.ts";
import { Segments } from "../../foundation/segments.tsx";
import type { Shelf } from "./store.ts";

const openFilters: readonly FileFilter[] = [
  { id: "all", label: "所有文件" },
  { id: "picture", label: "图片", kinds: ["image"] },
  { id: "paper", label: "文档和表格", kinds: ["document", "sheet", "pdf", "text"] },
];
const saveFilters: readonly FileFilter[] = [
  { id: "docx", label: "Word 文档 (.docx)", accept: ".docx", extension: ".docx" },
  { id: "pdf", label: "PDF (.pdf)", accept: ".pdf", extension: ".pdf" },
  { id: "md", label: "Markdown (.md)", accept: ".md", extension: ".md" },
];
const buttons: readonly [FilePickerMode, string][] = [["open", "选一个"], ["open-many", "选几个"], ["folder", "选文件夹"], ["save", "另存为"]];

function told(mode: FilePickerMode, result: FilePickerResult, nameOf: (id: string | null) => string): string {
  if (mode === "save") return `存成“${result.name}”，放在“${nameOf(result.folderId)}”${result.overwrite ? "，替换原来的" : ""}`;
  if (mode === "folder") return `选了文件夹“${nameOf(result.folderId)}”`;
  return `选了 ${result.entries.map((entry) => entry.name).join("、")}`;
}

export function PickerDemo({ shelf }: { shelf: Shelf }) {
  const [mode, setMode] = useState<FilePickerMode>("open");
  const [open, setOpen] = useState(false);
  const [state, setState] = useState<"normal" | "loading" | "failed">("normal");
  const [here, setHere] = useState("market");
  const [trail, setTrail] = useState<readonly string[]>([]);
  const [busy, setBusy] = useState(false);
  const [said, setSaid] = useState("同一个选择器，四种用法。");

  const visit = (id: string) => {
    setTrail((before) => [...before, here]);
    setHere(id);
    setState("normal");
  };
  const path = shelf.pathTo(here);
  const shared = {
    path,
    onNavigate: visit,
    onBack: () => {
      const last = trail.at(-1);
      if (last === undefined) return;
      setTrail(trail.slice(0, -1));
      setHere(last);
    },
    canBack: trail.length > 0,
    onUp: () => visit(path.at(-2)?.id ?? root.id),
    canUp: path.length > 1,
    entries: state === "normal" ? shelf.childrenOf(here) : [],
    loading: state === "loading",
    error: state === "failed" ? "这个位置现在连不上。" : null,
    onRetry: () => setState("normal"),
    places: [
      { id: root.id, name: root.name, icon: <Icon name="home" size="md" />, group: "位置" },
      { id: "market", name: "冬日市集", group: "位置" },
      { id: "photos", name: "现场照片", group: "常去" },
      { id: "posters", name: "海报", group: "常去" },
    ],
    onCreateFolder: (name: string) => {
      shelf.create(here, name);
    },
  };
  const finish = (kind: FilePickerMode) => (result: FilePickerResult) => {
    setBusy(true);
    setTimeout(() => {
      setBusy(false);
      setOpen(false);
      setSaid(told(kind, result, shelf.nameOf));
    }, 500);
  };

  return (
    <>
      <div className="du-files-demo-bar">
        {buttons.map(([one, label]) => (
          <Button key={one} size="sm" onClick={() => {
              setMode(one);
              setOpen(true);
            }}>
            {label}
          </Button>
        ))}
        <Segments size="sm"
          label="位置的情形"
          value={state}
          onChange={setState}
          options={[
            { value: "normal", label: "平常" },
            { value: "loading", label: "正在取" },
            { value: "failed", label: "连不上" },
          ]}
        />
        <span role="status">{said}</span>
      </div>
      <FilePicker
        key={mode}
        {...shared}
        open={open}
        mode={mode}
        max={3}
        busy={busy}
        filters={mode === "save" ? saveFilters : openFilters}
        defaultName="市集安排 第3版.docx"
        refuse={(entry) => (entry.status === "missing" ? "找不到这个文件的原件" : kindOf(entry) === "archive" ? "压缩包要先解开" : null)}
        onConfirm={finish(mode)}
        onCancel={() => setOpen(false)}
      />
      <FilePicker {...shared} inline mode="open-many" title="也能直接放在页面里" filters={openFilters} max={3} onConfirm={finish("open-many")} onCancel={() => setSaid("取消了")} />
    </>
  );
}
