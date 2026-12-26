import { useMemo, useState } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { writeClipboard } from "../../foundation/utils.ts";
import { DocumentHeader, DocumentNotice, DocumentReader, setTask, statsOf } from "../index.ts";
import { ago, annotations, article, authors, later, me, people, sources } from "./data.ts";
import { Toggle, useReport } from "./kit.tsx";
import { useNotes } from "./notes.ts";

/** 完整的阅读器：选字、批注、查找、目录、阅读设置，换新版本后批注各归原处。 */
export function Reading() {
  const report = useReport();
  const [offline, setOffline] = useState(false);
  const [content, setContent] = useState(article);
  const [news, setNews] = useState(false);
  const [latest, setLatest] = useState(false);
  const [updated, setUpdated] = useState(() => ago(180));
  const [active, setActive] = useState<string | null>(null);
  const notes = useNotes(annotations, me, offline);
  const stats = useMemo(() => statsOf(content), [content]);
  return (
    <>
      <div className="du-documents-demo-line">
        <Toggle checked={offline} onChange={setOffline}>断网</Toggle>
        <Button size="xs" disabled={news || latest} onClick={() => setNews(true)}>有人存了新版</Button>
        <span>选一段字试试。断网时发批注，字会留在输入框里。</span>
      </div>
      <DocumentReader className="du-documents-demo-reader" title="关于搬去新街口的说明" content={content} sources={sources} me={me} people={people}
        header={<DocumentHeader eyebrow="店务 / 搬迁" title="关于搬去新街口的说明" summary="理由、花费和步骤。请在旁边直接提意见。" authors={authors} updated={updated} stats={stats} />}
        notice={news && (
          <DocumentNotice icon="refresh" actions={<><Button size="xs" variant="ghost" onClick={() => setNews(false)}>稍后</Button><Button size="xs" onClick={() => { setContent(later); setUpdated(Date.now()); setLatest(true); setNews(false); }}>载入新版本</Button></>}>苏砚刚刚存了新版本</DocumentNotice>
        )}
        annotations={notes.annotations} comments={notes.handlers} currentMark={active} onCurrentMarkChange={setActive}
        onAnnotate={async (draft) => { const id = await notes.annotate(draft); if (draft.text) setActive(id); }}
        onQuote={(selection) => report(`带到对话：“${selection.text.slice(0, 24)}”`)}
        selectionActions={[{ id: "speak", label: "朗读", icon: "speaker", onSelect: (selection) => report(`朗读 ${selection.text.length} 个字`) }]}
        article={{
          numbered: true,
          onTask: (id, checked) => setContent((old) => setTask(old, id, checked)),
          onOpenLink: (href, event) => { event.preventDefault(); report(`打开链接 ${href}`); },
          onImage: (figure) => report(`查看大图：${figure.alt}`),
          onHeadingLink: ({ id, text }) => { void writeClipboard(`#${id}`).then((ok) => report(ok ? `已复制“${text}”的链接` : "没能复制")); },
        }}
        actions={<IconButton size="sm" icon="share" label="分享" onClick={() => report("分享")} />} />
    </>
  );
}
