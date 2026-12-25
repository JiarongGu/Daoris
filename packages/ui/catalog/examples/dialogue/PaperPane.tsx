/* 产物这一侧：看、选中就地改、改源文、翻版本、比较。改动都存成新的一版。 */
import { useRef, useState } from "react";
import { ArtifactStage, ArtifactWorkbench, CompareView, SelectionAsk, SourcePane, useTextSelection, type ContentTarget, type TextSelection } from "../../../src/artifacts/index.ts";
import { DiffView, diffText } from "../../../src/developer/index.ts";
import { Markdown } from "../../../src/documents/index.ts";
import { Button, newId } from "../../../src/foundation/index.ts";
import { useConfirm, useWorkspace } from "../../../src/navigation/index.ts";
import type { Change } from "./Chat.tsx";
import { me, paperPath } from "./samples.ts";
import { enqueue, pause, publish, resume, send, textOf, type Paper, type Said, type Talk } from "./script.ts";

const actions = [{ id: "short", label: "缩短" }, { id: "bold", label: "加粗" }];
const byMe = { name: me.name, kind: "person" } as const;

export function PaperPane({ talk, paper, onChange, onReturn }: { talk: Talk; paper: Paper; onChange: Change; onReturn: (entry?: string) => void }) {
  const side = useWorkspace()!.inspector, [confirm, dialog] = useConfirm();
  const { artifact, progress } = paper, { versions, status } = artifact, newest = versions.at(-1)?.id, shown = talk.view ?? newest;
  // 助手还在说话时，要求可以先排着；直接改源文要等它说完，免得被新的一版盖掉。
  const current = status === "ready" && shown === newest, editable = current && talk.state === "idle";

  const [compared, compare] = useState<{ from: string; to: string }>();
  const change = compared && diffText(textOf(paper, compared.from), textOf(paper, compared.to), { path: paperPath });

  // 开始写要求时焦点进了输入框，页面上的选区就没了，所以自己留一份。
  const page = useRef<HTMLDivElement>(null), selectable = current && !compared && !talk.dirty;
  const [selection, clear] = useTextSelection(page, selectable), [picked, pick] = useState<TextSelection>();
  if (!selectable) { if (picked) pick(undefined); } else if (selection && selection !== picked) pick(selection);
  const say = (said: Said) => onChange(now => (now.state === "running" ? enqueue : send)(now, said));
  const quoteOf = ({ text = "" }: ContentTarget) => ({ text, from: artifact.title });
  const release = () => { pick(undefined); clear(); };

  const number = shown ? versions.findIndex(version => version.id === shown) + 1 : 1;
  const origin = talk.entries.find(entry => entry.kind === "paper" && entry.version === number);
  const leave = () => { side.setOpen(false); onReturn(); };
  const look = async (view: string | undefined) => {
    if (talk.dirty && !await confirm({ title: "放弃没保存的修改？", description: "换到另一版后，源文里改过的内容不会保留。", confirmLabel: "放弃修改", tone: "danger" })) return;
    onChange(now => ({ ...now, view, dirty: false }));
  };
  const sheet = (text: string, streaming = false) => <Markdown className="dialogue-sheet" text={text} streaming={streaming} />;

  return <>
    <ArtifactWorkbench tools={origin && <Button size="sm" variant="ghost" onClick={() => {
      if (side.over) side.setOpen(false);
      onReturn(origin.id);
    }}>回到消息</Button>} artifact={artifact} versionId={shown} onVersionChange={view => void look(view ?? undefined)} onClose={leave}
      onRename={status === "ready" ? title => onChange(now => now.paper ? { ...now, paper: { ...now.paper, artifact: { ...now.paper.artifact, title } } } : now) : undefined}
      copyText={({ version }) => textOf(paper, version?.id)} onCompare={(from, to) => compare({ from: from.id, to: to.id })}
      onRestore={status === "ready" ? version => {
        if (talk.dirty) throw new Error("源文里有没保存的修改，先保存或放弃");
        onChange(now => publish(now, textOf(paper, version.id), { by: byMe, restoredFrom: version.id }));
      } : undefined}
      views={[
        { id: "page", label: "预览", icon: "eye", render: ({ version }) => (
          <ArtifactStage status={status} kind="document" progress={progress} onStop={() => onChange(pause)} onResume={talk.state === "paused" ? () => onChange(resume) : undefined}>
            {(version || paper.live) && <div ref={page}>{sheet(textOf(paper, version?.id), !version && status === "generating")}</div>}
          </ArtifactStage>
        ) },
        { id: "source", label: "源文", icon: "code", disabled: !versions.length, render: ({ version }) => (
          <SourcePane files={[{ path: paperPath, language: "Markdown", text: textOf(paper, version?.id) }]} onDirtyChange={dirty => onChange(now => ({ ...now, dirty }))}
            onSave={editable ? (_, text) => onChange(now => publish(now, text, { by: byMe, summary: "直接修改源文" })) : undefined} />
        ) },
      ]}
      cover={compared && change && <CompareView versions={versions} from={compared.from} to={compared.to} onChange={(from, to) => compare({ from, to })} onClose={() => compare(undefined)}
        stats={{ added: change.additions, removed: change.deletions }} renderChanges={() => <DiffView file={change} wrap />} renderVersion={({ id }) => sheet(textOf(paper, id))} />} />
    {picked && <SelectionAsk rect={picked.rect} target={{ id: newId("text"), kind: "text", label: "选中的文字", text: picked.text }} actions={actions} onClose={release}
      onAsk={({ text, targets: [target], action }) => say({ text, action, quote: target && quoteOf(target) })}
      onQuote={target => { onChange(now => ({ ...now, quotes: [{ id: newId("quote"), ...quoteOf(target) }] })); if (side.over) leave(); else onReturn(); }} />}
    {dialog}
  </>;
}
