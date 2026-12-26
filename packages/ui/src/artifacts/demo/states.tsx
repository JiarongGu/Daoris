import { VersionHistory } from "../../files/VersionHistory.tsx";
import { useState } from "react";
import { Button } from "../core/foundation.ts";
import {
  ArtifactCard, ArtifactStage, ArtifactTabs, BrowserActivity, ControlBanner, QuickExport, RevisionList, SiteActionRequest,
  type ArtifactKind, type ArtifactSummary, type SiteAction,
} from "../index.ts";
import { ago, helper } from "./content.ts";
import { Part, useLog, wait } from "./shell.tsx";

const kinds: readonly ArtifactKind[] = ["document", "code", "page", "slides", "sheet", "diagram"];
const opened: readonly ArtifactSummary[] = [
  { id: "o1", title: "周末徒步计划", kind: "app" }, { id: "o2", title: "正在写的周报", kind: "document", status: "generating" }, { id: "o3", title: "没做成的海报", kind: "image", status: "failed" }, { id: "o4", title: "一个名字特别长、标签里放不下的预算表", kind: "sheet" },
];
const site = (id: string, next: Partial<SiteAction>): SiteAction => ({ id, kind: "submit", address: "https://supplies.example/tea", title: "提交这份订单", ...next });

export function StatesScene() {
  const log = useLog();
  const [tabs, setTabs] = useState(opened);
  const [tab, setTab] = useState("o1");
  const [bone, setBone] = useState<ArtifactKind>("page");
  const [until, setUntil] = useState(() => Date.now() + 45_000);
  const settle = async () => { await wait(300); throw new Error("示例里这一步总是失败，用来看出错时的样子"); };

  return (
    <div className="du-artifacts-demo-stack">
      <Part title="对话里的卡片" note="正在写、停下、失败、被拦下，各自能做的事不同。">
        <div className="du-artifacts-demo-grid">
          <ArtifactCard title="周末徒步计划" kind="app" format="HTML" version={3} onOpen={() => log("onOpen")} />
          <ArtifactCard title="行前说明" kind="document" format="文稿" version={1} outdated onOpen={() => log("onOpen")} />
          <ArtifactCard title="项目周报" kind="document" status="generating" progress={{ label: "正在写第二节", value: 0.42, description: "86 行" }} onOpen={() => log("onOpen")} onStop={() => log("onStop")} />
          <ArtifactCard title="预算表" kind="sheet" status="generating" progress={{ label: "正在核对数字" }} onStop={() => log("onStop")} />
          <ArtifactCard title="五页提案" kind="slides" status="stopped" onOpen={() => log("onOpen")} onResume={settle} />
          <ArtifactCard title="旧书转让海报" kind="image" status="failed" error="画图的服务没有回应。" onRetry={settle} />
          <ArtifactCard title="借书登记" kind="app" status="blocked" error="管理员关闭了应用预览。" onOpen={() => log("onOpen")} />
          <ArtifactCard title="一个特别特别长的名字，长到卡片里怎么也放不下，只能在末尾省略" kind="code" format="TypeScript" size="sm" onOpen={() => log("onOpen")} />
        </div>
      </Part>

      <Part title="内容区的骨架" note="还没有内容时，按种类画出大概的样子。"
        tools={kinds.map((kind) => <Button key={kind} size="xs" variant={kind === bone ? "soft" : "ghost"} aria-pressed={kind === bone} onClick={() => setBone(kind)}>{{ document: "文档", code: "代码", page: "网页", slides: "幻灯片", sheet: "表格", diagram: "图示" }[kind as string]}</Button>)}>
        <div className="du-artifacts-demo-stages">
          <div><ArtifactStage status="generating" kind={bone} progress={{ label: "正在想怎么写" }} onStop={() => log("onStop")} /></div>
          <div><ArtifactStage status="failed" error={{ message: "页面打开时就报错了，什么都没有显示。", description: "ReferenceError: chart is not defined\n    at render (index.html:42:7)\n    at index.html:58:1" }} onRetry={settle} onRepair={async (note) => { log("onRepair", note); await wait(500); }} onFallback={() => log("onFallback")} /></div>
          <div><ArtifactStage status="stopped" onResume={() => log("onResume")} onRetry={() => log("onRetry")} /></div>
          <div><ArtifactStage /></div>
        </div>
      </Part>

      <Part title="同时开着几个产物" note="左右键切换，Delete 关掉，中键也行。">
        <ArtifactTabs artifacts={tabs} value={tab} onChange={(id) => { log("onChange", id); setTab(id); }}
          onClose={(id) => { log("onClose", id); const at = tabs.findIndex((item) => item.id === id); const rest = tabs.filter((item) => item.id !== id); setTabs(rest.length ? rest : opened); if (id === tab) setTab((rest[at] ?? rest.at(-1) ?? opened[0])?.id ?? ""); }} />
        <div className="du-artifacts-demo-tools">
          <QuickExport formats={[{ id: "md", label: "Markdown", icon: "fileText" }, { id: "docx", label: "Word", icon: "file" }, { id: "png", label: "图片", icon: "image", disabledReason: "内容太长，放不进一张图" }]} onExport={async (format) => { log("onExport", format); await wait(600); }} onMore={() => log("onMore")} />
          <QuickExport label="总会失败的导出" formats={[{ id: "pdf", label: "PDF" }]} onExport={settle} />
        </div>
      </Part>

      <Part title="网站操作确认" note="撤不回来的事要先勾一下，也不给“总是允许”。过时没答，就当没有允许。" tools={<Button size="sm" variant="ghost" icon="refresh" onClick={() => setUntil(Date.now() + 45_000)}>重新计时</Button>}>
        <div className="du-artifacts-demo-grid" data-tall>
          <SiteActionRequest action={site("w1", { kind: "delete", title: "删除 3 封旧邮件", address: "https://mail.example/inbox", reason: "你说过收据之外的都可以清掉。", by: helper, risk: "high" })} onAllow={settle} onDeny={(_, reason) => log("onDeny", reason)} />
          <SiteActionRequest action={site("w2", { kind: "upload", title: "上传报名材料", reason: "报名页要求附上这两份。", by: helper, files: ["报名表.pdf", "一寸照片.jpg"], expiresAt: until })} onAllow={(_, allowance) => log("onAllow", allowance)} onDeny={(_, reason) => log("onDeny", reason)} onTakeOver={() => log("onTakeOver")} />
          <div className="du-artifacts-demo-settled">
            <SiteActionRequest action={site("w3", { status: "allowed", note: "只这一次" })} onAllow={() => undefined} onDeny={() => undefined} />
            <SiteActionRequest action={site("w4", { status: "denied", note: "先不买，等下个月" })} onAllow={() => undefined} onDeny={() => undefined} />
            <SiteActionRequest action={site("w5", { status: "expired" })} onAllow={() => undefined} onDeny={() => undefined} />
            <SiteActionRequest action={site("w6", { status: "superseded" })} onAllow={() => undefined} onDeny={() => undefined} />
          </div>
        </div>
        <div className="du-artifacts-demo-banners">
          {(["working", "waiting", "handed", "done"] as const).map((state) => <ControlBanner key={state} state={state} actor={helper} doing={state === "working" ? "正在填写收货地址" : state === "waiting" ? "要不要提交订单" : undefined} onTakeOver={() => log("onTakeOver")} onHandBack={() => log("onHandBack")} onStop={() => log("onStop")} />)}
        </div>
      </Part>

      <Part title="还没有内容的地方">
        <div className="du-artifacts-demo-stages">
          <div><VersionHistory versions={[]} onChange={() => undefined} /></div>
          <div><RevisionList revisions={[]} /></div>
          <div><BrowserActivity actions={[]} /></div>
          <div>
            <RevisionList onRetry={settle} onCancel={() => log("onCancel")} revisions={[
              { id: "q1", text: "把标题改短一点", targets: [{ id: "q1t", kind: "element", label: "大标题", text: "周末徒步计划" }], status: "failed", error: "助手没有回应。", at: ago(0.2) },
              { id: "q2", text: "加一张地图", targets: [], status: "queued", at: ago(0.1) }, { id: "q3", text: "全部换成英文", targets: [], status: "cancelled", at: ago(0.3) },
            ]} />
          </div>
        </div>
      </Part>
    </div>
  );
}
