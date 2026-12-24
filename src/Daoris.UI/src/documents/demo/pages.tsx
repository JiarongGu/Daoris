import { useState } from "react";
import { PageViewer, type PageRender, type PageSize } from "../index.ts";
import { Toggle } from "./kit.tsx";

const titles = ["搬迁图册", "目录", "一层平面", "二层平面", "书架编号", "电路与灯光", "装卸口坡道", "搬运顺序", "过渡仓", "开门当天", "地图背面", "附录"];
const TOTAL = 24;
/* 每六页有一张横放的图纸。 */
const wide = (page: number) => page % 6 === 3;
const sizeOf = (page: number): PageSize => (wide(page) ? { width: 842, height: 595 } : { width: 595, height: 842 });

/** 一页图纸。真正的应用在这里放画布、图片或排好版的文字。 */
function Sheet({ page, width, height }: PageRender) {
  const size = sizeOf(page);
  const title = titles[(page - 1) % titles.length];
  const right = size.width - 56;
  return (
    <svg viewBox={`0 0 ${size.width} ${size.height}`} width={width} height={height} className="du-documents-demo-sheet" role="img" aria-label={`第 ${page} 页，${title}`}>
      <rect width={size.width} height={size.height} fill="#fffdf8" />
      <text x="56" y="92" fontSize={page === 1 ? 40 : 26} fontWeight="600" fill="#2a2823">{title}</text>
      <path d={`M56 112H${right}`} stroke="#b5623f" strokeWidth={page === 1 ? 4 : 1.5} />
      {wide(page) ? (
        <g fill="none" stroke="#5d594f" strokeWidth="3">
          <path d="M96 170h650v340H96zM330 170v150M330 380v130M540 170v210h206" />
          <path d="M96 420h-26l-18 40h44" stroke="#b5623f" />
          {Array.from({ length: 6 }, (_, at) => <path key={at} d={`M${126 + at * 32} 206v84`} strokeWidth="9" stroke="#cbb594" />)}
          {Array.from({ length: 4 }, (_, at) => <path key={at} d={`M370 ${214 + at * 38}h130`} strokeWidth="9" stroke="#cbb594" />)}
          <g fill="#5d594f" stroke="none" fontSize="17"><text x="180" y="340">童书</text><text x="410" y="446">阅读区</text><text x="616" y="286">旧书</text></g>
        </g>
      ) : (
        <g fill="#d9d2c3">
          {Array.from({ length: 22 }, (_, at) => <rect key={at} x="56" y={148 + at * 28} rx="3" height="9" width={(at * 37 + page * 53) % 7 === 0 ? 250 : 420 + ((at * 29 + page * 17) % 64)} />)}
        </g>
      )}
      <text x={right} y={size.height - 34} fontSize="13" textAnchor="end" fill="#8b8577">{page}</text>
    </svg>
  );
}

/** 固定页面：滚动、翻页、跳页、缩放、旋转、拖动。Ctrl 加滚轮以指着的那一点为中心缩放。 */
export function Pages() {
  const [broken, setBroken] = useState(false);
  const draw = (page: PageRender) => {
    if (broken && page.page === 2) throw new Error("示例：第 2 页读不出来");
    return <Sheet {...page} />;
  };
  return (
    <>
      <div className="du-documents-demo-line">
        <Toggle checked={broken} onChange={setBroken}>第 2 页读不出来</Toggle>
        <span>坏掉的一页不影响别的页。关掉之后，在那一页上按“重试”。</span>
      </div>
      <PageViewer className="du-documents-demo-reader" total={TOTAL} size={sizeOf} renderPage={draw} thumbnails={window.innerWidth > 720} />
    </>
  );
}
