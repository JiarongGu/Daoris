import { useState, type CSSProperties } from "react";
import { Button } from "../core/foundation.ts";
import { AnnotationLayer, RegionPicker, RevisionComposer, SlideDeck, type Annotation, type ContentTarget, type RevisionRequest, type Slide, type SlideRenderContext } from "../index.ts";
import { me } from "./content.ts";
import { newId, useLog, wait } from "./shell.tsx";

/* 一页就是一小块数据，由这里画成 1280 × 720。 */
interface Page extends Slide {
  variant: "cover" | "points" | "chart" | "quote" | "end";
  lead?: string;
  points?: readonly string[];
  bars?: readonly (readonly [string, number])[];
}

const first: readonly Page[] = [
  { id: "s1", variant: "cover", title: "秋季读书会", lead: "这一季读了什么，下一季想读什么", section: "开场", notes: "先请大家自己倒茶。\n不用自我介绍，都认识。" },
  { id: "s2", variant: "points", title: "这一季读了四本", points: ["《山家清供》：吃的和住的", "《看不见的城市》：一座城的五十五种说法", "《夜晚的潜水艇》：短，适合睡前", "《江村经济》：读得最慢的一本"], section: "回顾", notes: "每本说一句就好，后面有时间细聊。" },
  { id: "s3", variant: "chart", title: "每次来了多少人", lead: "第三次下大雨，只来了五个人", bars: [["九月初", 9], ["九月末", 12], ["十月初", 5], ["十月末", 11], ["十一月", 14]], notes: "十一月换了地方，人反而多了。" },
  { id: "s4", variant: "quote", title: "大家记住的一句话", lead: "“我们读书，是为了知道自己并不孤单。”", notes: "这句是谁说的，现场问一问。" },
  { id: "s5", variant: "points", title: "下一季怎么选书", points: ["每人提一本，写一句为什么", "投票选出四本，留一本给新来的人"], section: "下一季", status: "failed", error: "这一页画到一半断开了，其他页没有受影响。" },
  { id: "s6", variant: "points", title: "备用：往年书单", points: ["2024 年读过的八本", "2023 年读过的六本"], hidden: true, notes: "有人问起再放。" },
  { id: "s7", variant: "end", title: "下次见", lead: "一月第二个周六，老地方" },
];

function PageView({ page, context }: { page: Page; context: SlideRenderContext }) {
  const most = Math.max(1, ...(page.bars ?? []).map(([, count]) => count));
  return (
    <div className="du-artifacts-demo-page" data-variant={page.variant}>
      <h1>{page.title}</h1>
      {page.lead && <p>{page.lead}</p>}
      {page.points && <ul>{page.points.map((point) => <li key={point}>{point}</li>)}</ul>}
      {page.bars && (
        <div className="du-artifacts-demo-bars" role="img" aria-label={page.bars.map(([name, count]) => `${name} ${count} 人`).join("，")}>
          {page.bars.map(([name, count]) => <span key={name} style={{ "--_h": `${(count / most) * 100}%` } as CSSProperties}><b>{count}</b><i /><small>{name}</small></span>)}
        </div>
      )}
      <footer><span>秋季读书会</span><span>{context.number}</span></footer>
    </div>
  );
}

export function SlidesScene() {
  const log = useLog();
  const [pages, setPages] = useState(first);
  const [at, setAt] = useState("s1");
  const [notes, setNotes] = useState<readonly (Annotation & { slide: string })[]>([
    { id: "sn1", slide: "s3", by: { name: "周然", kind: "person" }, at: Date.now() - 7_200_000, text: "十月初那次要不要注明是因为下雨？", target: { id: "sn1t", kind: "area", label: "第三根柱子", area: { x: 0.42, y: 0.5, width: 0.14, height: 0.38 } } },
  ]);
  const [active, setActive] = useState<string | null>(null);
  const [marking, setMarking] = useState(false);
  const [draft, setDraft] = useState<ContentTarget>();
  const [target, setTarget] = useState<ContentTarget>();
  const [working, setWorking] = useState(false);

  const page = pages.find((item) => item.id === at) ?? pages[0];
  const change = (id: string, next: Partial<Page>) => setPages((old) => old.map((item) => (item.id === id ? { ...item, ...next } : item)));
  const insert = (after: string | undefined, fresh: Page) => {
    setPages((old) => { const index = old.findIndex((item) => item.id === after); return [...old.slice(0, index + 1), fresh, ...old.slice(index + 1)]; });
    setAt(fresh.id);
  };
  const drop = (slide: Slide) => {
    log("onDelete", slide.title);
    const index = pages.findIndex((item) => item.id === slide.id);
    setPages((old) => old.filter((item) => item.id !== slide.id));
    if (slide.id === at) setAt((pages[index + 1] ?? pages[index - 1])?.id ?? "");
  };
  const ask = async (request: RevisionRequest) => {
    log("onSubmit", request.text);
    const id = request.targets[0]?.locator ?? at;
    setWorking(true);
    await wait(1200);
    setPages((old) => old.map((item) => {
      if (item.id !== id) return item;
      const exact = /[“"「]([^”"」]+)[”"」]/u.exec(request.text)?.[1];
      if (exact) return { ...item, title: exact };
      if (/少|短|精简/u.test(request.text) && item.points) return { ...item, points: item.points.slice(0, 2) };
      return item.points ? { ...item, points: [...item.points, request.text] } : { ...item, lead: request.text };
    }));
    setWorking(false);
    setTarget(undefined);
  };

  return (
    <div className="du-artifacts-demo-deck">
      <SlideDeck title="秋季读书会" slides={pages} value={at} onChange={(id) => { log("onChange", id); setAt(id); setActive(null); setDraft(undefined); setMarking(false); }}
        renderSlide={(slide, context) => <PageView page={slide as Page} context={context} />} presenter
        onReorder={(next) => { log("onReorder", next.map((item) => item.title).join(" → ")); setPages(next as Page[]); }}
        onNotesChange={(slide, text) => { log("onNotesChange", slide.title); change(slide.id, { notes: text }); }}
        onAdd={(after) => { log("onAdd", after?.title); insert(after?.id, { id: newId("s"), variant: "points", title: "新的一页", points: ["在下面写一句，请助手来填"] }); }}
        onDuplicate={(slide) => { log("onDuplicate", slide.title); const { section: _, ...rest } = slide as Page; insert(slide.id, { ...rest, id: newId("s") }); }}
        onHide={(slide, hidden) => { log("onHide", `${slide.title}：${hidden ? "隐藏" : "显示"}`); change(slide.id, { hidden }); }}
        onDelete={drop}
        onAsk={(slide) => { log("onAsk", slide.title); setTarget({ id: slide.id, kind: "slide", label: `第 ${pages.findIndex((item) => item.id === slide.id) + 1} 页`, text: slide.title, locator: slide.id }); }}
        onRetry={async (slide) => { log("onRetry", slide.title); change(slide.id, { status: "generating" }); await wait(1400); setPages((old) => old.map((item) => { if (item.id !== slide.id) return item; const { error: _, ...rest } = item; return { ...rest, status: "ready" }; })); }}
        overlay={(slide) => (
          <>
            <RegionPicker active={marking} onCancel={() => setMarking(false)} onSelect={(area) => { log("onPick"); setMarking(false); setDraft({ id: newId("area"), kind: "area", label: `第 ${pages.indexOf(slide as Page) + 1} 页的一块`, area }); }} />
            <AnnotationLayer annotations={notes.filter((note) => note.slide === slide.id)} current={active} onCurrentChange={setActive} draft={draft} onCancelDraft={() => setDraft(undefined)}
              onSubmitDraft={(where, text) => { log("onSubmitDraft", text); setNotes((old) => [...old, { id: newId("sn"), slide: slide.id, by: me, at: Date.now(), text, target: where }]); setDraft(undefined); }}
              onReply={(note, text) => { log("onReply", text); setNotes((old) => old.map((item) => (item.id === note.id ? { ...item, replies: [...(item.replies ?? []), { id: newId("r"), by: me, at: Date.now(), text }] } : item))); }}
              onResolve={(note, resolved) => { log("onResolve", String(resolved)); setNotes((old) => old.map((item) => (item.id === note.id ? { ...item, status: resolved ? "resolved" : "open" } : item))); }}
              onDelete={(note) => { log("onDelete", note.text); setActive(null); setNotes((old) => old.filter((item) => item.id !== note.id)); }} />
          </>
        )} />
      <RevisionComposer targets={target ? [target] : []} onRemoveTarget={() => setTarget(undefined)} busy={working} onSubmit={ask} placeholder={target ? undefined : `对“${page?.title ?? "这一页"}”说点什么`}
        suggestions={["标题改成“我们读完的书”", "精简到两条"]} tools={<Button size="xs" variant={marking ? "soft" : "ghost"} tone={marking ? "accent" : "neutral"} icon="crop" aria-pressed={marking} onClick={() => setMarking(!marking)}>框一块加批注</Button>} />
    </div>
  );
}
