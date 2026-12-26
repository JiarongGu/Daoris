import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { Compare as CompareChapter } from "./demo/compare.tsx";
import { Edges as EdgesChapter } from "./demo/edges.tsx";
import { Report } from "./demo/kit.tsx";
import { Pages as PagesChapter } from "./demo/pages.tsx";
import { Pieces as PiecesChapter } from "./demo/pieces.tsx";
import { Reading as ReadingChapter } from "./demo/reading.tsx";
import { Review as ReviewChapter } from "./demo/review.tsx";
import { Writing as WritingChapter } from "./demo/writing.tsx";
import "./demo/demo.css";

export default {
  title: "组织/文档与批注", id: "documents",
  decorators: [(Story) => <Report value={action("宿主收到")}><div className="du-documents-demo"><div className="du-documents-demo-body"><Story /></div></div></Report>],
} satisfies Meta;

export const Reading = { name: "阅读与批注", render: () => <ReadingChapter /> };
export const Review = { name: "校阅", render: () => <ReviewChapter /> };
export const Compare = { name: "版本对比", render: () => <CompareChapter /> };
export const Pages = { name: "翻页与缩放", render: () => <PagesChapter /> };
export const Writing = { name: "Markdown", render: () => <WritingChapter /> };
export const Pieces = { name: "零件", render: () => <PiecesChapter /> };
export const Edges = { name: "状态与边界", render: () => <EdgesChapter /> };
