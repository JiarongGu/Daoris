import type { Meta } from "@storybook/react-vite";
import "./base.css";
import "./demo/demo.css";
import { AssetDemo, DropDemo, GlyphDemo } from "./demo/AssetDemo.tsx";
import { BrowserDemo } from "./demo/BrowserDemo.tsx";
import { HistoryDemo } from "./demo/HistoryDemo.tsx";
import { PickerDemo } from "./demo/PickerDemo.tsx";
import { useShelf } from "./demo/store.ts";
import { ConflictDemo, TransferDemo } from "./demo/TransferDemo.tsx";

export default {
  title: "组织/文件与传输", id: "files",
  decorators: [(Story) => <div className="du-files-root du-files-demo"><Story /></div>],
} satisfies Meta;

const Browsing = () => <BrowserDemo shelf={useShelf()} />;
const Picking = () => <PickerDemo shelf={useShelf()} />;

export const Browse = { name: "文件管理", render: () => <Browsing /> };
export const Assets = { name: "素材排序", render: () => <AssetDemo /> };
export const Drop = { name: "收文件", render: () => <DropDemo /> };
export const Picker = { name: "选择器", render: () => <Picking /> };
export const Transfer = { name: "传输", render: () => <TransferDemo /> };
export const Conflict = { name: "同名冲突", render: () => <ConflictDemo /> };
export const History = { name: "版本与历史", render: () => <HistoryDemo /> };
export const Glyph = { name: "图形与名字", render: () => <GlyphDemo /> };
