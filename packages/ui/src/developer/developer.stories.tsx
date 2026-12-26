import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { Blocks as BlocksChapter } from "./demo/Blocks.tsx";
import { Commands as CommandsChapter } from "./demo/Commands.tsx";
import { Comparing } from "./demo/Comparing.tsx";
import { ReportContext } from "./demo/kit.tsx";
import { Merging } from "./demo/Merging.tsx";
import { Problems as ProblemsChapter } from "./demo/Problems.tsx";
import { Reading as ReadingChapter } from "./demo/Reading.tsx";
import { Reviewing } from "./demo/Reviewing.tsx";
import { Terminals } from "./demo/Terminals.tsx";
import "./demo/demo.css";

export default {
  title: "组织/代码与终端", id: "developer",
  decorators: [(Story) => <ReportContext value={action("宿主收到")}><div className="du-developer-demo"><main><Story /></main></div></ReportContext>],
} satisfies Meta;

export const Review = { name: "审阅变更", render: () => <Reviewing /> };
export const Reading = { name: "读代码", render: () => <ReadingChapter /> };
export const Compare = { name: "单份对照", render: () => <Comparing /> };
export const Merge = { name: "处理冲突", render: () => <Merging /> };
export const Terminal = { name: "终端输出", render: () => <Terminals /> };
export const Commands = { name: "命令", render: () => <CommandsChapter /> };
export const Problems = { name: "问题与调用栈", render: () => <ProblemsChapter /> };
export const Blocks = { name: "行文里的代码", render: () => <BlocksChapter /> };
