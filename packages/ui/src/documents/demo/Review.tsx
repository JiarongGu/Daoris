import { useState } from "react";
import { Button, IconButton } from "../../foundation/Button.tsx";
import { newId } from "../../foundation/utils.ts";
import { applyRevisions, DocumentReader, pendingRevisions, placeMarks, toMarkdown, type Revision, type RevisionState } from "../index.ts";
import { article, me, revisions as given, sources } from "./data.ts";
import { useReport } from "./Kit.tsx";

/** 校阅：逐条或一并处理建议，处理完自动走到下一条，每一步都能撤回。 */
export function Review() {
  const report = useReport();
  const [revisions, setRevisions] = useState(given);
  const [past, setPast] = useState<Revision[][]>([]);
  const [active, setActive] = useState<string | null>(null);
  const change = (next: Revision[]) => { setPast([...past, revisions]); setRevisions(next); };
  const decide = (id: string, state: RevisionState) => {
    const order = pendingRevisions(revisions, placeMarks(article, revisions));
    const at = order.findIndex((revision) => revision.id === id);
    const next = order[at + 1] ?? order[at - 1];
    change(revisions.map((revision) => (revision.id === id ? { ...revision, state } : revision)));
    setActive(next?.id ?? null);
  };
  const all = (state: RevisionState) => {
    change(revisions.map((revision) => ((revision.state ?? "open") === "open" ? { ...revision, state } : revision)));
    setActive(null);
  };
  const left = revisions.filter((revision) => (revision.state ?? "open") === "open").length;
  return (
    <>
      <div className="du-documents-demo-line"><span>接受、不接受都会走到下一条。选中文字可以自己提建议。上面的“原文”“改后”随时能看。</span></div>
      <DocumentReader className="du-documents-demo-reader" title="关于搬去新街口的说明（校阅中）" content={article} sources={sources} me={me} defaultOutline={false}
        revisions={revisions} currentMark={active} onCurrentMarkChange={setActive}
        onSuggest={({ anchor, insert, reason }) => {
          const id = newId("edit");
          change([...revisions, { id, anchor, insert, author: me, at: Date.now(), ...(reason ? { reason } : {}) }]);
          setActive(id);
        }}
        review={{ onAccept: (id) => decide(id, "accepted"), onReject: (id) => decide(id, "rejected"), onAcceptAll: () => all("accepted"), onRejectAll: () => all("rejected") }}
        actions={(
          <>
            <IconButton size="sm" icon="undo" label="撤回上一步" disabled={past.length === 0} onClick={() => { setRevisions(past[past.length - 1]); setPast(past.slice(0, -1)); }} />
            <Button size="sm" variant="solid" disabledReason={left > 0 ? `还有 ${left} 条没处理` : undefined}
              onClick={() => report(`定稿，共 ${toMarkdown(applyRevisions(article, revisions).content).length} 个字符的 Markdown`)}>定稿</Button>
          </>
        )} />
    </>
  );
}
