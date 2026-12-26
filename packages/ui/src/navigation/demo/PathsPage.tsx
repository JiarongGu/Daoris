import { useRef, useState } from "react";
import { Button } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { Breadcrumbs, HistoryButtons, Outline, Pagination, Steps } from "../index";
import { Board, Line, Piece, useSay, wait } from "./Kit";

const way = ["工作区", "客户访谈", "2026 年", "第三季度", "原始材料", "第二场_客服主管_录音整理稿.md"], chapters = ["背景", "访谈对象", "主要诉求", "等待时间", "报表导出", "与上季度的差别", "建议", "下一步"];

export function PathsPage() {
  const say = useSay(), [page, setPage] = useState(4), [busy, setBusy] = useState(false), [step, setStep] = useState("data"), [at, setAt] = useState(2), scroll = useRef<HTMLDivElement>(null);
  const crumbs = way.map((label, i) => ({ id: "w" + i, label, icon: i ? undefined : <Icon name="home" />, onSelect: () => say("前往 " + label), siblings: i === 1 ? ["客户访谈", "改版方案", "日常事务"].map(name => ({ id: name, label: name, checked: name === label, onSelect: () => say("切换到 " + name) })) : undefined }));
  const go = async (next: number) => { setBusy(true); await wait(500); setPage(next); setBusy(false); };
  return <Board>
    <Piece title="当前位置" note="放不下时中间收进菜单，当前项始终看得见。可以列出同级。拖右下角改变宽度。">
      <div className="du-navigation-demo-resize"><Breadcrumbs items={crumbs} /></div><Breadcrumbs items={crumbs.slice(0, 2)} size="sm" /><Breadcrumbs items={crumbs.slice(0, 1)} />
      <Line label="前进与后退"><HistoryButtons places={chapters.map((label, i) => ({ id: "h" + i, label }))} index={at} onNavigate={setAt} /><span>{chapters[at]}</span><span className="du-navigation-demo-small">右键列出更多</span></Line>
    </Piece>
    <Piece title="分页" note="翻页时按钮位置不动。超过十页可以直接跳。">
      <Pagination page={page} pageSize={20} total={386} busy={busy} onPageChange={go} /><Pagination compact size="sm" page={2} pageSize={10} total={35} onPageChange={next => say(`第 ${next} 页`)} /><Pagination page={1} pageSize={20} total={0} onPageChange={() => {}} />
    </Piece>
    <Piece wide title="步骤" note="走过的步骤可以回去，后面的不能跳。">
      <Steps label="导入数据" current={step} onSelect={setStep} items={[{ id: "file", label: "选择文件", description: "访谈.csv" }, { id: "data", label: "对应字段", description: "12 列" }, { id: "check", label: "检查", state: step === "check" ? undefined : "next" }, { id: "done", label: "完成" }]} />
      <Line><Button size="sm" onClick={() => setStep(({ file: "data", data: "check", check: "done" } as Record<string, string>)[step] ?? "file")}>{step === "done" ? "重新开始" : "下一步"}</Button></Line>
      <Steps label="出错的步骤" size="sm" current="b" items={[{ id: "a", label: "上传" }, { id: "b", label: "校验", state: "failed", description: "第 14 行缺少日期" }, { id: "c", label: "入库", optional: "可选" }]} />
    </Piece>
    <Piece wide title="页面目录" note="跟着阅读位置走。右边的短线是另一种样子，适合长对话。">
      <div className="du-navigation-demo-reader"><Outline items={chapters.map((label, i) => ({ id: "ch" + i, label, depth: i > 2 && i < 6 ? 1 : 0 }))} scroll={scroll} />
        <div ref={scroll} className="du-navigation-scroll" tabIndex={-1}>{chapters.map((title, i) => <section key={title} id={"ch" + i}><h4>{title}</h4><p>这里是「{title}」的内容。三位受访者的说法不完全一样，引用时请注明是哪一场。</p><p>第二场给出了具体数字，第一场和第三场只有感受。两者不要混在一起计算。</p></section>)}</div>
        <Outline variant="ticks" items={chapters.map((label, i) => ({ id: "ch" + i, label, depth: i > 2 && i < 6 ? 1 : 0 }))} scroll={scroll} label="短线目录" /></div>
    </Piece>
  </Board>;
}
