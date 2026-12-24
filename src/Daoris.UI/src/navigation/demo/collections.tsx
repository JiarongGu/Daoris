import { useMemo, useRef, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { Icon } from "../../foundation/icon.tsx";
import { changeNode, findNode, List, moveNodes, removeNodes, TabStrip, Tree, type ListItem, type TreeHandle, type TreeNode } from "../index";
import { Board, files, Frame, Line, Piece, useSay, wait } from "./kit";

const names = ["整理访谈记录", "核对预算合计", "改写发布稿", "比较供应商报价", "准备周会材料", "回复客户来信", "更新入门说明", "检查引用出处"], people = ["周宁", "陈默", "林一", "许言"];
const make = (from: number, count: number): ListItem[] => Array.from({ length: count }, (_, i) => { const at = from + i; return { id: "t" + at, label: `${names[at % names.length]} ${at + 1}`, description: `${people[at % people.length]} · ${at % 3 ? "进行中" : "等待答复"}`, leading: <Icon name={at % 3 ? "clock" : "bell"} />, meta: `${(at * 7) % 24}:${String((at * 13) % 60).padStart(2, "0")}`, disabled: at === 3 }; });
const huge: TreeNode[] = Array.from({ length: 200 }, (_, at) => ({ id: "h" + at, label: `批次 ${at + 1}`, icon: (open: boolean) => open ? "folderOpen" as const : "folder" as const, children: Array.from({ length: 100 }, (_, i) => ({ id: `h${at}-${i}`, label: `记录 ${at + 1}-${i + 1}.json`, icon: "file" })) }));
const everything = huge.map(node => node.id);

export function CollectionsPage() {
  const say = useSay(), [nodes, setNodes] = useState<readonly TreeNode<string>[]>(files), [query, setQuery] = useState(""), [ticked, setTicked] = useState<string[]>(["r1", "n1"]), tree = useRef<TreeHandle>(null), made = useRef(0);
  const [items, setItems] = useState(() => make(0, 40)), [more, setMore] = useState<"idle" | "busy" | "failed">("idle"), [chosen, setChosen] = useState<string[]>([]), [state, setState] = useState<string | null>("loading"), [order, setOrder] = useState(() => make(100, 6).map(({ description: _, ...item }) => item));
  const [listQuery, setListQuery] = useState(""), failed = useRef(false);
  const grouped = useMemo(() => make(200, 60).map((item, at) => ({ ...item, description: undefined, group: ["today", "week", "old"][Math.floor(at / 20)] })), []);
  const add = async () => {
    setMore("busy");
    await wait(900);
    // 第二次会失败一次，好看到重试。
    if (items.length === 80 && !failed.current) { failed.current = true; setMore("failed"); return; }
    setItems(all => [...all, ...make(all.length, 40)]);
    setMore("idle");
  };
  const name = (id: string) => findNode(files, id)?.label ?? id;
  return <Board>
    <Piece title="文件树" note="F2 改名，拖动或 Alt 加方向键移动，Shift 与 Ctrl 多选，右键有菜单。直接打字可以跳到，拼音首字母也行。">
      <Line><input className="du-navigation-demo-input" value={query} onChange={event => setQuery(event.target.value)} placeholder="筛选，如 zlg 或 整理稿" aria-label="筛选文件" />
        <Button size="sm" onClick={() => tree.current?.reveal("r2")}>定位到第二场录音</Button></Line>
      <Frame height={340}><Tree ref={tree} label="项目文件" nodes={nodes} selectionMode="multiple" defaultExpanded={["interview", "plan"]} filter={query} onActivate={node => say("打开 " + node.label)}
        loadChildren={async (node, signal) => { await wait(900, signal); if (node.id === "broken") throw new Error("服务器没有回应"); return ["年度总结.pdf", "品牌手册.pdf", "会议照片"].map((label, at) => ({ id: `${node.id}-${at}`, label, icon: at === 2 ? "folder" as const : "file" as const, children: at === 2 ? [] : undefined })); }}
        onRename={(node, label) => { setNodes(changeNode(nodes, node.id, old => ({ ...old, label }))); say(`已改名为「${label}」`); }} checkName={(_, label) => /[\\/:*?"<>|]/.test(label) ? "名称里不能有 \\ / : * ? \" < > |" : null}
        onMove={(ids, target) => { setNodes(moveNodes(nodes, ids, target)); say(`移动了 ${ids.length} 项`); }}
        menu={(node, ids) => [{ id: "open", label: "打开", shortcut: "Enter", disabled: ids.length > 1, onSelect: () => say("打开 " + node.label) }, { id: "rename", label: "重命名", icon: "edit", shortcut: "F2", disabled: ids.length > 1 || node.fixed },
          { id: "new", label: "新建文件夹", icon: "folder", disabled: !node.children, onSelect: () => { const id = "new" + ++made.current; setNodes(changeNode(nodes, node.id, old => ({ ...old, children: [{ id, label: "新文件夹", icon: files[0]!.icon, children: [] }, ...old.children ?? []] }))); tree.current?.reveal(node.id); requestAnimationFrame(() => { tree.current?.reveal(id); tree.current?.rename(id); }); } },
          { type: "separator" }, { id: "delete", label: ids.length > 1 ? `删除 ${ids.length} 项` : "删除", icon: "trash", danger: true, onSelect: () => { setNodes(removeNodes(nodes, ids)); say(`删除了 ${ids.length} 项`); } }]} /></Frame>
    </Piece>
    <Piece title="勾选与两万行" note="勾选只记在末端，上级显示半选。下面这棵树有 20,200 行，只画看得见的。">
      <Frame height={150}><Tree label="选择材料" size="sm" nodes={files.slice(0, 2)} selectionMode="none" defaultExpanded={["interview", "raw", "plan"]} ticked={ticked} onTickedChange={setTicked} /></Frame>
      <p className="du-navigation-demo-small">已勾选 {ticked.length} 个文件{ticked.length ? "：" + ticked.map(name).join("、") : ""}</p>
      <Frame height={180}><Tree label="大量记录" size="sm" nodes={huge} defaultExpanded={everything} /></Frame>
    </Piece>
    <Piece title="列表：多选与续载" note="勾选框、Shift 连选、Ctrl A 全选。滚到底部自动续载，第三页会失败一次。">
      <Line><input className="du-navigation-demo-input" value={listQuery} onChange={event => setListQuery(event.target.value)} placeholder="筛选，如 hdys" aria-label="筛选任务" /><span className="du-navigation-demo-small">共 {items.length} 条</span></Line>
      <Frame height={360}><List label="任务" items={items} selectionMode="multiple" boxes selected={chosen} onSelectedChange={setChosen} filter={listQuery} hasMore={items.length < 200} loadingMore={more === "busy"} moreProblem={more === "failed" ? "没有续上" : undefined} onLoadMore={add}
        onActivate={item => say("打开 " + item.label)} menu={(item, ids) => [{ id: "done", label: ids.length > 1 ? `完成 ${ids.length} 项` : "标为完成", icon: "check", onSelect: () => say(`${item.label} 等 ${ids.length} 项已完成`) }, { id: "copy", label: "复制链接", icon: "copy", onSelect: () => say("已复制") }]}
        bar={(ids, clear) => <><Button size="sm" variant="ghost" icon="archive" onClick={() => { setItems(all => all.filter(item => !ids.includes(item.id))); clear(); say(`归档了 ${ids.length} 项`); }}>归档</Button><Button size="sm" variant="ghost" icon="trash" onClick={() => { setItems(all => all.filter(item => !ids.includes(item.id))); clear(); say(`删除了 ${ids.length} 项`); }}>删除</Button></>} /></Frame>
    </Piece>
    <Piece title="分组、排序与状态" note="分组名滚动时留在顶上。第二个列表可以拖动，或用 Alt 加上下键排序。">
      <Frame height={170}><List label="按时间分组" items={grouped} groups={[{ id: "today", label: "今天" }, { id: "week", label: "本周" }, { id: "old", label: "更早" }]} follow onSelectedChange={ids => say("选中 " + ids[0])} /></Frame>
      <Frame height={190}><List label="优先顺序" items={order} onReorder={ids => { setOrder(ids.map(id => order.find(item => item.id === id)!)); say("顺序已更新"); }} /></Frame>
      <TabStrip variant="segment" size="sm" label="列表状态" value={state} onValueChange={setState} items={[{ id: "loading", label: "加载中" }, { id: "empty", label: "空" }, { id: "failed", label: "失败" }]} />
      <Frame height={190}><List label="状态示例" items={[]} loading={state === "loading"} problem={state === "failed" ? "连接超时，内容没有取回来。" : undefined} onRetry={() => { setState("loading"); setTimeout(() => setState("empty"), 1200); }} empty="还没有任务，新建一个试试" /></Frame>
    </Piece>
  </Board>;
}
