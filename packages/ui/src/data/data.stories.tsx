import type { Meta } from "@storybook/react-vite";
import { action } from "storybook/actions";
import { Charts } from "./demo/Charts.tsx";
import { Drills, States as StatesChapter, Timelines } from "./demo/More.tsx";
import { Overview as OverviewChapter } from "./demo/Overview.tsx";
import { Report } from "./demo/Parts.tsx";
import { Tables as TablesChapter } from "./demo/Tables.tsx";
import "./demo/demo.css";

export default {
  title: "组织/表格与图表", id: "data",
  decorators: [(Story) => <Report value={action("宿主收到")}><div className="du-data-demo"><main><Story /></main></div></Report>],
} satisfies Meta;

export const Overview = { name: "总览", render: () => <OverviewChapter /> };
export const Tables = { name: "表格与筛选", render: () => <TablesChapter /> };
export const Plots = { name: "图表", render: () => <Charts /> };
export const Times = { name: "时间线", render: () => <Timelines /> };
export const Drill = { name: "钻取与详情", render: () => <Drills /> };
export const States = { name: "状态", render: () => <StatesChapter /> };
