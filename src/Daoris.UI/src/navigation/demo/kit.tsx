import { createContext, useContext, type ReactNode } from "react";
import type { TreeNode } from "../index";

/** 最近一次操作的结果，显示在页脚，也读给读屏。 */
export const Said = createContext<(words: string) => void>(() => {});
export const useSay = () => useContext(Said);

export function Piece({ title, note, wide, children }: { title: string; note?: string; wide?: boolean; children: ReactNode }) {
  return <section className="du-navigation-demo-piece" data-wide={wide ? "" : undefined}>
    <header><h3>{title}</h3>{note && <p>{note}</p>}</header><div className="du-navigation-demo-body">{children}</div>
  </section>;
}
export const Board = ({ children }: { children: ReactNode }) => <div className="du-navigation-demo-board">{children}</div>;
export const Line = ({ children, label }: { children: ReactNode; label?: string }) => <div className="du-navigation-demo-line">{label && <span className="du-navigation-demo-label">{label}</span>}{children}</div>;
export const Frame = ({ children, height = 300 }: { children: ReactNode; height?: number }) => <div className="du-navigation-demo-frame" style={{ height }}>{children}</div>;

export const wait = (time: number, signal?: AbortSignal) => new Promise<void>((resolve, reject) => {
  const timer = setTimeout(resolve, time);
  signal?.addEventListener("abort", () => { clearTimeout(timer); reject(new DOMException("aborted", "AbortError")); }, { once: true });
});

const folder = (open: boolean) => open ? "folderOpen" as const : "folder" as const, file = "file";
export const files: TreeNode<string>[] = [
  { id: "interview", label: "访谈记录", icon: folder, children: [
    { id: "raw", label: "原始录音", icon: folder, children: [
      { id: "r1", label: "第一场_产品经理.m4a", icon: file, meta: "38 分", data: "audio" }, { id: "r2", label: "第二场_客服主管.m4a", icon: file, meta: "52 分", data: "audio" }] },
    { id: "n1", label: "整理稿.md", icon: file, meta: "12 KB", data: "text" }, { id: "n2", label: "要点摘录.md", icon: file, meta: "4 KB", data: "text" }] },
  { id: "plan", label: "方案", icon: folder, children: [
    { id: "p1", label: "第三季度改版方案.docx", icon: file, meta: "2 处改动", data: "text" }, { id: "p2", label: "预算与排期.xlsx", icon: file, meta: "96 KB", data: "sheet" }] },
  { id: "empty", label: "待归档", icon: folder, children: [] },
  { id: "remote", label: "共享盘（打开时读取）", icon: folder, branch: true },
  { id: "broken", label: "旧服务器（会失败）", icon: folder, branch: true },
  { id: "readme", label: "说明.md", icon: file, meta: "1 KB", data: "text" },
  { id: "locked", label: "系统配置.json", icon: file, meta: "只读", fixed: true, disabled: true, data: "text" },
];
