import { useEffect, useRef, useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { ConflictResolver, TransferQueue, TransferSummary } from "../index.ts";
import type { FileConflict, Transfer } from "../index.ts";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { ago, scene } from "./sample.ts";

const MB = 1024 * 1024;

const begin: readonly Transfer[] = [
  { id: "t1", name: "预告片_夜景_剪辑2.mp4", direction: "upload", state: "running", size: 148 * MB, done: 61 * MB, speed: 6 * MB, speeds: [4, 5, 7, 6, 8, 5, 6].map((n) => n * MB), from: "这台电脑", to: "冬日市集" },
  { id: "t2", name: "现场照片", kind: "folder", direction: "upload", state: "running", size: 86 * MB, done: 12 * MB, speed: 3 * MB, speeds: [2, 3, 2, 4, 3, 3].map((n) => n * MB), item: 4, items: 23, from: "相机卡", to: "现场照片" },
  { id: "t3", name: "主海报.psd", direction: "upload", state: "queued", size: 212 * MB, to: "海报" },
  { id: "t4", name: "合唱_排练录音.wav", direction: "upload", state: "queued", size: 48 * MB, to: "暖场音乐" },
  { id: "t5", name: "供电与照明资料.zip", direction: "download", state: "queued", size: 64 * MB, to: "下载" },
  { id: "t6", name: "摊主名单.xlsx", direction: "upload", state: "conflict", size: 92 * 1024, to: "摊位" },
  { id: "t7", name: "志愿者说明会.pptx", direction: "upload", state: "failed", size: 12.6 * MB, done: 7.1 * MB, reason: "对方的空间满了。清出 6 MB 以后可以接着传。" },
  { id: "t8", name: "场地平面图.svg", direction: "download", state: "done", size: 214 * 1024, done: 214 * 1024, to: "下载", finishedAt: ago(4) },
];

const single: readonly FileConflict[] = [
  {
    id: "t6",
    name: "摊主名单.xlsx",
    incoming: { size: 92 * 1024, modifiedAt: ago(26), by: "林小满", where: "这台电脑" },
    existing: { size: 88 * 1024, modifiedAt: ago(60 * 27), by: "场地助手", where: "冬日市集 / 摊位" },
  },
];

/** 用计时器假装在传。真的应用把自己的进度写进 transfers 就行。 */
export function TransferDemo() {
  const [transfers, setTransfers] = useState(begin);
  const [offline, setOffline] = useState(false);
  const [resolving, setResolving] = useState(false);
  const [collapsed, setCollapsed] = useState(false);
  const serial = useRef(0);

  useEffect(() => {
    if (offline) return;
    const timer = setInterval(
      () =>
        setTransfers((before) => {
          if (!before.some((one) => one.state === "running" || one.state === "checking" || one.state === "queued")) return before;
          const next = before.map((one): Transfer => {
            if (one.state === "checking") return { ...one, state: "done", done: one.size, finishedAt: Date.now() };
            if (one.state !== "running") return one;
            const speed = (2 + Math.random() * 8) * MB;
            const done = Math.min(one.size ?? 0, (one.done ?? 0) + speed * 0.8);
            const speeds = [...(one.speeds ?? []), speed].slice(-16);
            const item = one.items ? Math.max(1, Math.ceil((done / (one.size ?? 1)) * one.items)) : undefined;
            return done >= (one.size ?? 0) ? { ...one, done, item, state: "checking", speed: 0 } : { ...one, done, item, speed, speeds };
          });
          /* 同时最多传两个，空出来就接上排在最前的。 */
          let room = 2 - next.filter((one) => one.state === "running").length;
          return next.map((one) => (one.state === "queued" && room-- > 0 ? { ...one, state: "running" as const, done: one.done ?? 0 } : one));
        }),
      800,
    );
    return () => clearInterval(timer);
  }, [offline]);

  const set = (ids: readonly string[], change: (one: Transfer) => Partial<Transfer>) => setTransfers((before) => before.map((one) => (ids.includes(one.id) ? { ...one, ...change(one) } : one)));

  return (
    <>
      <div className="du-files-demo-bar">
        <TransferSummary transfers={transfers} expanded={!collapsed} onClick={() => setCollapsed(!collapsed)} />
        <Checkbox checked={offline} onChange={setOffline} label="断网" />
        <Button size="sm" icon="plus" onClick={() => {
            const n = (serial.current += 1);
            setTransfers((before) => [...before, { id: `new-${n}`, name: `补拍 ${n}.jpg`, direction: "upload", state: "queued", size: (4 + (n % 5) * 3) * MB, to: "现场照片" }]);
          }}>
          再传一个
        </Button>
        <Button size="sm" variant="ghost" onClick={() => setTransfers(begin)}>
          重来
        </Button>
        <Button size="sm" variant="ghost" onClick={() => setTransfers([])}>
          清空
        </Button>
      </div>
      <div className="du-files-demo-two" data-ratio="queue">
        <div className="du-files-demo-dock">
          <TransferQueue
            transfers={offline ? transfers.map((one) => (one.state === "running" ? { ...one, state: "paused", speed: 0, reason: "等网络恢复" } : one)) : transfers}
            collapsed={collapsed}
            onCollapsedChange={setCollapsed}
            notice={offline ? "网络断了，恢复后会接着传，不用重来。" : undefined}
            onPause={(ids) => set(ids, () => ({ state: "paused", speed: 0 }))}
            onResume={(ids) => !offline && set(ids, () => ({ state: "queued" }))}
            onCancel={(ids) => set(ids, () => ({ state: "canceled", speed: 0 }))}
            onRetry={(ids) => set(ids, (one) => ({ state: "queued", reason: undefined, done: one.state === "canceled" ? 0 : one.done }))}
            onDismiss={(ids) => setTransfers((before) => before.filter((one) => !ids.includes(one.id)))}
            onReveal={() => undefined}
            onResolve={() => setResolving(true)}
            onReorder={({ order }) =>
              setTransfers((before) => {
                /* 只有排队的在换位置，其他的留在原处。 */
                const byId = new Map(before.map((one) => [one.id, one]));
                const line = [...order];
                return before.map((one) => (one.state === "queued" ? (byId.get(line.shift() ?? "") ?? one) : one));
              })
            }
          />
        </div>
        {resolving ? (
          <div className="du-files-demo-card">
            <ConflictResolver
              conflicts={single}
              destination="摊位"
              taken={["摊主名单.xlsx", "摊位 1.pdf"]}
              onCancel={() => {
                set(["t6"], () => ({ state: "canceled" }));
                setResolving(false);
              }}
              onConfirm={(decisions) => {
                const made = decisions.t6;
                set(["t6"], () => (made?.action === "skip" ? { state: "canceled" } : { state: "queued", name: made?.name ?? "摊主名单.xlsx" }));
                setResolving(false);
              }}
            />
          </div>
        ) : (
          <div className="du-files-demo-note">
            <strong>可以试的</strong>
            <p>停下再继续；把排队的往上拖，或选中后按 Alt 加上下键；断开网络；给“摊主名单”点“去处理”。</p>
            <p>队列不自己推算完成，状态全由应用给。所以断线、换电脑之后，显示的还是真实情况。</p>
          </div>
        )}
      </div>
    </>
  );
}

const clashes: readonly FileConflict[] = [
  { id: "c1", name: "入口灯串.jpg", incoming: { size: 4.1 * MB, modifiedAt: ago(40), width: 4032, height: 3024, by: "周野", where: "相机卡", thumbnail: scene(2, true) }, existing: { size: 3.1 * MB, modifiedAt: ago(200), width: 3024, height: 2268, by: "周野", where: "现场照片", thumbnail: scene(7) } },
  { id: "c2", name: "热红酒摊.jpg", identical: true, incoming: { size: 3.8 * MB, modifiedAt: ago(220), thumbnail: scene(3), where: "相机卡" }, existing: { size: 3.8 * MB, modifiedAt: ago(220), thumbnail: scene(3), where: "现场照片" } },
  { id: "c3", name: "市集安排 第3版.docx", incoming: { size: 1.2 * MB, modifiedAt: ago(60 * 30), by: "周野", where: "邮件附件" }, existing: { size: 1.4 * MB, modifiedAt: ago(12), by: "林小满", where: "冬日市集" } },
  { id: "c4", name: "海报", kind: "folder", incoming: { count: 5, modifiedAt: ago(90), where: "移动硬盘" }, existing: { count: 4, modifiedAt: ago(50), where: "冬日市集" } },
  { id: "c5", name: "预算与实际支出.xlsx", incoming: { size: 391 * 1024, modifiedAt: ago(20), by: "预算助手" }, existing: { size: 386 * 1024, modifiedAt: ago(300), by: "预算助手" } },
];

export function ConflictDemo() {
  const [round, setRound] = useState(0);
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<string | null>(null);
  return (
    <>
      <div className="du-files-demo-bar">
        <Button size="sm" icon="refresh" onClick={() => {
            setRound(round + 1);
            setResult(null);
          }}>
          重来
        </Button>
        <span role="status">{result ?? "数字键选，上下键换文件。都定下来之前不能继续。"}</span>
      </div>
      <div className="du-files-demo-card" data-tall>
        <ConflictResolver
          key={round}
          conflicts={clashes}
          destination="冬日市集"
          taken={clashes.map((one) => one.name)}
          busy={busy}
          onCancel={() => setResult("一个都没有放进去")}
          onConfirm={(decisions) => {
            setBusy(true);
            setTimeout(() => {
              setBusy(false);
              setResult(`应用收到了 ${Object.keys(decisions).length} 个决定`);
            }, 900);
          }}
        />
      </div>
    </>
  );
}
