import { useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Article, CommentThread, DocumentHeader, DocumentReader, DocumentState, Markdown, parseMarkdown, RevisionCard, type DocumentStateKind } from "../index.ts";
import { ago, annotations, helper, me, revisions } from "./data.ts";
import { Piece, useReport } from "./Kit.tsx";

type Shown = "loading" | "short" | DocumentStateKind;
const choices: [Shown, string][] = [["loading", "正在打开"], ["failed", "没能打开"], ["missing", "找不到"], ["denied", "没有权限"], ["unsupported", "格式不支持"], ["empty", "空文档"], ["short", "只有一句"]];
const short = parseMarkdown("今天先到这里。");
const blank = parseMarkdown("");

const broken = `![仓库的平面图](https://example.invalid/plan.png "地址失效的图，可以重新载入")

引用了一份不在手边的资料[@nowhere]，还有一条没写内容的脚注[^missing]。

一个不该执行的链接：[点我](javascript:alert(1))，它只剩下文字。`;

const stretched = `| 编号 | 书架 | 楼层 | 朝向 | 层数 | 每层册数 | 总册数 | 箱数 | 搬运批次 | 负责的人 |
| --- | --- | --- | --- | ---: | ---: | ---: | ---: | --- | --- |
| A-01 | 文学 | 一层 | 南 | 7 | 34 | 238 | 6 | 第一晚 | 苏砚 |
| B-12 | 历史 | 二层 | 北 | 7 | 35 | 245 | 7 | 第二晚 | 周禾 |

很长的路径也不会把版面撑开：\`warehouse/2026/spring/relocation/shelves/second-floor/north-wall/B-12/inventory-final-final-3.csv\``;

/** 状态与边界。每一种都说清楚是怎么回事、能做什么。 */
export function Edges() {
  const report = useReport();
  const [shown, setShown] = useState<Shown>("failed");
  const lost = annotations.find((annotation) => annotation.id === "note-lost");
  const retry = () => new Promise<void>((resolve) => { setTimeout(() => { resolve(); setShown("short"); }, 900); });
  const state = shown === "loading" || shown === "short" || shown === "empty" ? undefined : (
    <DocumentState kind={shown} description={shown === "failed" ? "EBUSY: 搬迁说明.md 正被另一个程序占用" : undefined} onRetry={shown === "failed" ? retry : undefined}
      actions={shown === "denied" ? <Button size="sm" onClick={() => report("已向店长申请权限")}>申请权限</Button> : shown === "unsupported" ? <Button size="sm" icon="external" onClick={() => report("用其他应用打开")}>用其他应用打开</Button> : undefined} />
  );
  return (
    <>
      <div className="du-documents-demo-line" role="group" aria-label="文档的状态">
        {choices.map(([value, name]) => <Button key={value} size="xs" aria-pressed={value === shown} onClick={() => setShown(value)}>{name}</Button>)}
      </div>
      <DocumentReader className="du-documents-demo-reader" data-short="" title="搬迁说明" state={state} content={shown === "loading" ? undefined : shown === "empty" ? blank : short}
        header={shown === "short" ? <DocumentHeader title="搬迁说明" authors={[me]} updated={ago(3)} /> : undefined} />
      <div className="du-documents-demo-board">
        <Piece title="坏图、缺资料、缺脚注、不安全的链接"><Markdown measure="full" text={broken} /></Piece>
        <Piece title="很宽的表格和很长的路径"><Markdown measure="full" text={stretched} /></Piece>
        <Piece title="应用自己的内容" text="上面一块由应用来画；下面一块没有人认得，如实说明。">
          <Article measure="full" parts={parts} content={[
            { id: "map", type: "custom", name: "地图", text: "新街口老粮站的位置" },
          ]} />
          <Article measure="full" content={[{ id: "poll", type: "custom", name: "投票" }]} />
        </Piece>
        {lost && <Piece title="原文已经改掉的批注"><CommentThread annotation={lost} lost quote me={me.id} onReply={(_, text) => report(`回复：${text}`)} /></Piece>}
        <Piece title="改不上去的建议" text="原文没了就不能接受，但仍看得到、可以拒绝。">
          <RevisionCard lost revision={{ ...revisions[0], author: helper }} onAccept={() => report("接受")} onReject={() => report("不接受")} />
        </Piece>
      </div>
    </>
  );
}

const parts = {
  custom: (block: { text?: string }) => <div className="du-documents-demo-map" role="img" aria-label={block.text}><span>{block.text}</span></div>,
};
