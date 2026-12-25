import { useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { describeOperation, OperationHistory, UndoNotice, VersionHistory } from "../index.ts";
import type { FileOperation, FileVersion } from "../index.ts";
import { Segments } from "../../foundation/segments.tsx";
import { ago, people, versions } from "./sample.ts";

const operations: readonly FileOperation[] = [
  { id: "o1", type: "rename", at: ago(3), actor: people.man, targets: [{ id: "a", name: "市集安排 第3版.docx" }], from: "市集安排.docx", to: "市集安排 第3版.docx" },
  { id: "o2", type: "move", at: ago(18), actor: people.writer, targets: [{ id: "b", name: "入口灯串.jpg" }, { id: "c", name: "热红酒摊.jpg" }, { id: "d", name: "手工蜡烛.jpg" }], from: "冬日市集", to: "现场照片" },
  { id: "o3", type: "delete", at: ago(41), actor: people.man, targets: [{ id: "e", name: "草稿_横版.png" }] },
  { id: "o4", type: "tag", at: ago(95), actor: people.budget, targets: [{ id: "f", name: "预算与实际支出.xlsx" }] },
  { id: "o5", type: "copy", at: ago(60 * 25), actor: people.ye, targets: [{ id: "g", name: "主海报.psd" }], to: "海报", state: "failed", reason: "复制出来的那份正被另一个程序打开" },
  { id: "o6", type: "upload", at: ago(60 * 26), actor: people.ye, targets: [{ id: "h", name: "合唱_排练录音.wav" }, { id: "i", name: "雪夜小调.mp3" }], to: "暖场音乐" },
  { id: "o7", type: "create", at: ago(60 * 24 * 9), actor: people.man, targets: [{ id: "market", name: "冬日市集", kind: "folder" }], locked: "已经过了三十步，只留记录" },
];

export function HistoryDemo() {
  const [state, setState] = useState<"normal" | "loading" | "empty" | "failed">("normal");
  const [log, setLog] = useState(operations);
  const [list, setList] = useState<readonly FileVersion[]>(versions);
  const [selected, setSelected] = useState<string | null>("v10");
  const [restoring, setRestoring] = useState<string | null>(null);
  const [notice, setNotice] = useState<{ id: string; text: string; undo?: () => void } | null>(null);

  const turn = (ids: readonly string[], to: "done" | "undone") => {
    /* 先显示正在做，过一会儿才有结果，和真的一样。 */
    setLog((before) => before.map((one) => (ids.includes(one.id) ? { ...one, state: "working" } : one)));
    setTimeout(() => setLog((before) => before.map((one) => (ids.includes(one.id) ? { ...one, state: to, reason: undefined } : one))), 600);
  };
  const change = (version: FileVersion, patch: Partial<FileVersion>) => setList((before) => before.map((one) => (one.id === version.id ? { ...one, ...patch } : one)));
  const failed = state === "failed" ? "记录在另一台电脑上，现在连不上。" : null;

  return (
    <>
      <div className="du-files-demo-bar">
        <Segments size="sm"
          label="历史的情形"
          value={state}
          onChange={setState}
          options={[
            { value: "normal", label: "平常" },
            { value: "loading", label: "正在取" },
            { value: "empty", label: "还没有" },
            { value: "failed", label: "没取到" },
          ]}
        />
        <Button size="sm" onClick={() => setNotice({ id: String(Date.now()), text: describeOperation({ type: "delete", targets: [{ id: "x", name: "旧书摊.jpg" }] }), undo: () => setNotice(null) })}>
          看撤销提示
        </Button>
        <div className="du-files-demo-inline">
          <UndoNotice id={notice?.id ?? null} onUndo={notice?.undo} onClose={() => setNotice(null)}>
            {notice?.text}
          </UndoNotice>
        </div>
      </div>
      <div className="du-files-demo-two">
        <div className="du-files-demo-card" data-scroll>
          <h3>市集安排 第3版.docx</h3>
          <VersionHistory
            versions={state === "normal" ? list : []}
            loading={state === "loading"}
            error={failed}
            onRetry={() => setState("normal")}
            selectedId={selected}
            onSelect={(version) => setSelected(version.id)}
            onOpen={(version) => setNotice({ id: `open-${Date.now()}`, text: `应用会打开${version.name ? `“${version.name}”` : "这一版"}` })}
            onCompare={(older, newer) => setNotice({ id: `compare-${Date.now()}`, text: `应用会比较“${older.name ?? older.id}”和“${newer.name ?? newer.id}”` })}
            onName={(version, name) => change(version, { name: name || undefined })}
            onPin={(version, pinned) => change(version, { pinned })}
            onDownload={(version) => setNotice({ id: `download-${Date.now()}`, text: `应用会下载 ${version.name ?? version.id}` })}
            restoringId={restoring}
            onRestore={(version) => {
              setRestoring(version.id);
              setTimeout(() => {
                const id = `restored-${Date.now()}`;
                setList((before) => [{ id, at: Date.now(), actor: people.man, size: version.size, restoredFrom: version.id }, ...before]);
                setRestoring(null);
                setSelected(id);
                setNotice({ id, text: "恢复好了，之前的内容也还在", undo: () => {
                  setList((before) => before.filter((one) => one.id !== id));
                  setNotice(null);
                } });
              }, 800);
            }}
          />
        </div>
        <div className="du-files-demo-card" data-scroll>
          <h3>冬日市集里发生过的事</h3>
          <OperationHistory
            operations={state === "normal" ? log : []}
            loading={state === "loading"}
            error={failed}
            onRetry={() => setState("normal")}
            onUndo={(operation) => turn([operation.id], "undone")}
            onRedo={(operation) => turn([operation.id], "done")}
            onRewind={(_, steps) => turn(steps.map((step) => step.id), "undone")}
            onReveal={(target) => setNotice({ id: `reveal-${Date.now()}`, text: `应用会找到“${target.name}”` })}
          />
        </div>
      </div>
    </>
  );
}
