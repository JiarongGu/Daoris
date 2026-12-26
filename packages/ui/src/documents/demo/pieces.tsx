import { useMemo, useRef, useState } from "react";
import {
  Citation, DocumentCode, CommentComposer, CommentThread, defaultReading, HighlightSwatches, Markdown, DocumentOutline, outlineOf, PageJump, Prose, ReadingSettings, SourceList, ZoomControl,
  FindBar, useFind, type HighlightTone, type ReadingPreferences, type ZoomLevel,
} from "../index.ts";
import { ago, article, me, people, sources } from "./data.ts";
import { useNotes } from "./notes.ts";
import { Piece, useReport } from "./kit.tsx";

const callouts = `> [!NOTE]
> 平常的补充说明。

> [!TIP]- 点开看一个办法
> 收起来的内容，查找和跳转时会自己展开。

> [!CAUTION] 不能挽回
> 旧书清走之后，就没有第二份了。`;

const types = `汉字的*着重*用着重号，不用斜体；中文 English 混排时自动留缝。~~删掉的~~、==划出来的==、<u>下划线</u>、H<sub>2</sub>O、x<sup>2</sup>、\`行内代码\`和 <kbd>Ctrl</kbd> 都在同一条基线上。`;

function Finder() {
  const root = useRef<HTMLDivElement>(null);
  const find = useFind(root);
  return (
    <>
      <FindBar find={find} autoFocus={false} className="du-documents-demo-find" />
      <div ref={root}><Markdown measure="full" text="粮站的墙是砖，梁是木。墙要先加固，梁不用动。Ｗall 与 wall 默认算同一个词。" /></div>
    </>
  );
}

/** 单独取用的零件。 */
export function Pieces() {
  const report = useReport();
  const [tone, setTone] = useState<HighlightTone>("yellow");
  const [zoom, setZoom] = useState<ZoomLevel>(1);
  const [page, setPage] = useState(3);
  const [reading, setReading] = useState<ReadingPreferences>({ ...defaultReading, typeface: "serif" });
  const outline = useMemo(() => outlineOf(article), []);
  const [section, setSection] = useState(outline[0]?.id);
  return (
    <div className="du-documents-demo-board">
      <Piece title="阅读设置" text="改一项，下面马上变。">
        <ReadingSettings value={reading} onChange={setReading} paged={false} />
        <Prose scale={reading.scale} typeface={reading.typeface} leading={reading.leading} measure={reading.measure} indent={reading.indent} justify={reading.justify} className="du-documents-demo-sample">
          <div className="du-documents-body"><p>老粮站建于一九五八年，砖墙木架，层高五米二。空了六年，屋顶完好，地面有返潮。</p><p>它离地铁站三百五十米，隔壁是小学，对面是菜市场，一天里总有人经过。</p></div>
        </Prose>
      </Piece>
      <Piece title="目录" text="上下键走动，左右键收起展开，回车跳过去。标题多时可以筛选。">
        <DocumentOutline items={outline} current={section} filterable onSelect={(id) => { setSection(id); report(`跳到 #${id}`); }} note={(id) => (id === "place" ? 2 : undefined)} />
      </Piece>
      <Piece title="文字的细节"><Markdown measure="full" text={types} /></Piece>
      <Piece title="查找" text="默认不分大小写与全角半角。"><Finder /></Piece>
      <Piece title="提示块"><Markdown measure="full" text={callouts} /></Piece>
      <Piece title="引用标" text="停上去看出处，按下固定。几份资料合在一枚里，左右键翻看。">
        <p className="du-documents-demo-sentence">这里总有人经过<Citation sources={sources.slice(1)} numbers={[2, 3]} onOpen={(source) => report(`打开资料：${source.title}`)} />，而房租不到一成半<Citation sources={sources.slice(0, 1)} variant="name" />。</p>
      </Piece>
      <Piece title="批注输入" text="Ctrl 加回车发出。第一次会失败，字还在。"><Composer /></Piece>
      <Piece title="挂在别的东西旁边的讨论" text="不钉在文字上，也能回复、@ 人、了结。这里用回车发出，Shift 加回车换行。"><Aside /></Piece>
      <Piece title="小控件">
        <div className="du-documents-demo-line">
          <HighlightSwatches value={tone} onChange={setTone} />
          <ZoomControl value={zoom} onChange={setZoom} fits={false} />
          <PageJump page={page} total={12} onChange={setPage} />
        </div>
      </Piece>
      <Piece title="代码块" text="长代码先收起，行号不会被复制走。" wide>
        <DocumentCode title="shelves.ts" language="ts" lineNumbers maxLines={8} text={Array.from({ length: 22 }, (_, at) => `shelf(${at + 1}, { row: "${"ABCD"[at % 4]}", books: ${180 + ((at * 37) % 90)} });`).join("\n")} />
      </Piece>
      <Piece title="资料条" text="放在一段回答的末尾，横着排成一行。" wide><SourceList sources={sources} layout="strip" onOpen={(source) => report(`打开资料：${source.title}`)} /></Piece>
    </div>
  );
}

function Aside() {
  const { annotations: [thread], handlers } = useNotes(hours, me, false);
  return thread ? <CommentThread annotation={thread} title="场地时段" me={me.id} people={people} sendKey="enter" current {...handlers} /> : null;
}

const hours = [{
  id: "hours", author: people[1]!, at: ago(240), comments: [
    { id: "h1", author: people[1]!, at: ago(240), text: "管理处说周六上午可以，下午要让给合唱团。" },
    { id: "h2", author: me, at: ago(180), text: "那就排在上午，@苏砚 你把开场提前半小时。", state: "failed" as const },
  ],
}];

function Composer() {
  const report = useReport();
  const tries = useRef(0);
  return (
    <CommentComposer onSubmit={(text) => new Promise<void>((resolve, reject) => {
      setTimeout(() => {
        tries.current += 1;
        if (tries.current === 1) { reject(new Error("没有网络")); return; }
        report(`已发出：${text}`);
        resolve();
      }, 600);
    })} />
  );
}
