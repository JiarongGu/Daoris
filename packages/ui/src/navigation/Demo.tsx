import { useCallback, useEffect, useState } from "react";
import { enLabels, NavigationProvider, TabStrip } from "./index";
import { CollectionsPage } from "./demo/collections";
import { CommandsPage } from "./demo/commands";
import { Said } from "./demo/kit";
import { OverlaysPage } from "./demo/overlays";
import { PathsPage } from "./demo/paths";
import { TabsPage } from "./demo/tabs";
import { WindowPage } from "./demo/window";
import "./demo/demo.css";

const pages = [["window", "完整窗口", WindowPage], ["tabs", "标签与分栏", TabsPage], ["collections", "树与列表", CollectionsPage], ["overlays", "菜单与浮层", OverlaysPage], ["commands", "命令与快捷键", CommandsPage], ["paths", "路径与进度", PathsPage]] as const;
const sizes = [["sm", "小"], ["md", "中"], ["lg", "大"]] as const;

export default function Demo() {
  const [page, setPage] = useState<string>("window"), [size, setSize] = useState<(typeof sizes)[number][0]>("md"), [english, setEnglish] = useState(false), [said, setSaid] = useState<{ words: string } | null>(null);
  const Page = pages.find(([id]) => id === page)![2], say = useCallback((words: string) => setSaid({ words }), []);
  useEffect(() => { if (!said) return; const timer = setTimeout(() => setSaid(null), 2800); return () => clearTimeout(timer); }, [said]);
  return <NavigationProvider size={size} labels={english ? enLabels : undefined}><Said value={say}><div className="du-navigation-scope du-navigation-demo" data-page={page}>
    <header className="du-navigation-demo-head"><TabStrip variant="soft" size="md" label="示例" value={page} onValueChange={setPage} items={pages.map(([id, label]) => ({ id, label }))} />
      <TabStrip variant="segment" size="sm" label="尺寸" value={size} onValueChange={id => setSize(id as typeof size)} items={sizes.map(([id, label]) => ({ id, label }))} />
      <button type="button" className="du-navigation-demo-lang" aria-pressed={english} title="组件自己的字换成英文，示例里的话不变" onClick={() => setEnglish(!english)}>EN</button></header>
    <main key={page}><Page /></main>
    <p className="du-navigation-demo-said" role="status" data-shown={said ? "" : undefined}>{said?.words}</p>
  </div></Said></NavigationProvider>;
}
