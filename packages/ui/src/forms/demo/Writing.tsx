import { useEffect, useMemo, useRef, useState } from "react";
import { Button, TextButton } from "../../foundation/button.tsx";
import {
  AttachmentEditor, blockCommands, commandTrigger, Composer, emptyDoc, Field, mentionTrigger, RichEditor, RichText, Segmented, SelectableList, Select, Switch, toMarkdown,
  useAttachments, zh,
} from "../index.ts";
import type { ComposerMessage, ComposerReference, Doc, QueuedMessage, Trigger, Upload } from "../index.ts";
import { files, makePicture, models, pause, people, sample } from "./data.ts";
import { Block, useSay } from "./parts.tsx";

function useTriggers(): Trigger[] {
  const say = useSay();
  return useMemo(() => [
    {
      ...mentionTrigger({ kind: "person", label: "提到" }),
      load: async (query: string, { signal }: { signal: AbortSignal }) => {
        await pause(180, signal);
        return [...people.map((one) => ({ ...one, group: "成员" })), ...files.map((one) => ({ ...one, group: "文件" }))]
          .filter((one) => !query || one.label.toLowerCase().includes(query.toLowerCase()) || one.keywords?.some((word) => word.startsWith(query.toLowerCase())));
      },
      onPick: (option, { store, from }) => store.mention({ kind: option.value.includes(".") ? "file" : "person", id: option.value, label: option.label }, from),
    },
    commandTrigger([
      { value: "review", label: "审阅改动", description: "逐个文件看一遍", group: "命令", keywords: ["review"], run: ({ store }) => store.insert("请审阅当前的改动：") },
      { value: "log", label: "记一笔", group: "命令", run: () => say("命令", "记一笔") },
      ...blockCommands(zh),
    ]),
  ], [say]);
}

export function RichDemo() {
  const say = useSay();
  const [doc, setDoc] = useState<Doc>(sample);
  const [view, setView] = useState<"look" | "source">("look");
  const triggers = useTriggers();
  return (
    <div className="du-forms-demo-grid">
      <Block title="富文本" about="选中文字浮出格式栏；# 、-、1.、[]、》、``` 加空格会自动成形，紧接着按退格还原。" wide>
        <Field label="项目说明">
          <RichEditor
            toolbar
            value={doc}
            onValueChange={(next) => {
              setDoc(next);
              say("项目说明", `${next.length} 段`);
            }}
            triggers={triggers}
            minRows={8}
            placeholder="写点什么，/ 插入内容"
            onFiles={(list) => say("正文收到文件", list.map((file) => file.name))}
            footer={<span>Ctrl K 加链接 · Alt ↑↓ 移动一段 · Alt F10 到格式栏</span>}
          />
        </Field>
      </Block>
      <Block title="读出来的样子" wide>
        <Segmented aria-label="显示方式" size="sm" value={view} onValueChange={setView} options={[{ value: "look", label: "显示" }, { value: "source", label: "Markdown" }]} />
        {view === "look"
          ? <RichText value={doc} onMention={(mention) => say("点了提及", mention.label)} onToggle={(block, at) => setDoc(doc.map((one, index) => (index === at ? { ...block, done: !block.done } : one)))} />
          : <pre className="du-forms-demo-source">{toMarkdown(doc)}</pre>}
      </Block>
      <Block title="只读"><Field label="已定稿" readOnly><RichEditor value={sample} minRows={3} maxRows={8} /></Field></Block>
      <Block title="停用与出错">
        <Field label="停用" disabled><RichEditor defaultValue={emptyDoc()} minRows={2} placeholder="项目归档后不能修改" /></Field>
        <Field label="出错" error="说明至少写一句"><RichEditor minRows={2} placeholder="还没有写" /></Field>
      </Block>
    </div>
  );
}

/** 假装上传：有快有慢，名字里带“失败”的第一次传不上去 */
function useFakeUpload(): Upload {
  const failed = useRef(new Set<string>());
  return async (item, { signal, onProgress }) => {
    for (let part = 0; part < 1; part += 0.07) {
      await pause(90 + Math.min(260, item.size / 40000), signal);
      onProgress(part);
      if (part > 0.4 && item.name.includes("失败") && !failed.current.has(item.id)) {
        failed.current.add(item.id);
        throw new Error("网络断开了，已传的部分会接着用");
      }
    }
    return { remote: `file/${item.id}` };
  };
}

export function AttachDemo() {
  const say = useSay();
  const upload = useFakeUpload();
  const [layout, setLayout] = useState<"list" | "grid">("list");
  const attachments = useAttachments({
    upload, maxSize: 20 * 1024 * 1024, maxCount: 8, onChange: (items) => say("附件", items.map((item) => `${item.name}（${item.state}）`)),
  });
  const plain = useAttachments({ accept: ".md,.txt,image/*", maxSize: 512 * 1024, maxCount: 3 });
  const seeded = useRef(false);
  const seed = async () => {
    attachments.add([
      await makePicture("窗外.png"), await makePicture("傍晚.png", 262),
      new File(["# 会议记录\n\n- 先做表单\n- 周五之前给第一版\n"], "会议记录.md", { type: "text/markdown" }),
      new File([new Uint8Array(900_000)], "失败一次的录音.m4a", { type: "audio/mp4" }),
    ]);
  };
  useEffect(() => {
    if (seeded.current) return;
    seeded.current = true;
    void seed();
  });
  return (
    <div className="du-forms-demo-grid">
      <Block title="附件编辑" about="改名、写说明、排序、裁图、改文本、暂停与重试。移除之后八秒内可以撤销。" wide>
        <div className="du-forms-demo-line">
          <Segmented aria-label="排列" size="sm" value={layout} onValueChange={setLayout} options={[{ value: "list", label: "列表" }, { value: "grid", label: "网格" }]} />
          <Button size="sm" onClick={() => attachments.add([new File([new Uint8Array(0)], "空的.txt"), new File([new Uint8Array(21 * 1024 * 1024)], "太大的.zip")])}>放进两个不合格的</Button>
        </div>
        <AttachmentEditor attachments={attachments} layout={layout} captions={layout === "list"} aria-label="项目附件" />
      </Block>
      <Block title="有限制，不上传">
        <Field label="封面与说明" group><AttachmentEditor attachments={plain} /></Field>
      </Block>
      <Block title="停用"><Field label="附件" group disabled><AttachmentEditor attachments={plain} /></Field></Block>
    </div>
  );
}

export function ComposeDemo() {
  const say = useSay();
  const triggers = useTriggers();
  const upload = useFakeUpload();
  const attachments = useAttachments({ upload, maxCount: 10 });
  const [busy, setBusy] = useState(false);
  const [fail, setFail] = useState(false);
  const [byEnter, setByEnter] = useState(true);
  const [sent, setSent] = useState<ComposerMessage[]>([]);
  const [queue, setQueue] = useState<QueuedMessage[]>([]);
  const [doc, setDoc] = useState<Doc>(emptyDoc);
  const waiting = useRef(new Map<string, ComposerMessage>());
  const [references, setReferences] = useState<ComposerReference[]>([{ id: "q", label: "林知夏 的消息", excerpt: "校验时机这一段我觉得可以再短一点，另外“先放过，再及时”这句很好，放到最前面。" }]);

  const send = async (message: ComposerMessage) => {
    await pause(300);
    if (fail) throw new Error("没有连上，内容已经放回来了");
    setReferences([]);
    if (busy) {
      const id = String(Date.now());
      waiting.current.set(id, message);
      setQueue((last) => [...last, { id, text: message.text }]);
      return;
    }
    say("发送", message.markdown);
    setSent((last) => [...last, message]);
    setBusy(true);
  };
  return (
    <div className="du-forms-demo-compose">
      <div className="du-forms-demo-line">
        <Switch size="sm" checked={busy} onCheckedChange={setBusy} label="对方正在工作" />
        <Switch size="sm" checked={fail} onCheckedChange={setFail} label="这次发不出去" />
        <Switch size="sm" checked={byEnter} onCheckedChange={setByEnter} label="回车发送" />
      </div>
      <div className="du-forms-demo-thread" role="log" aria-label="已发送">
        {sent.length ? sent.map((message, at) => (
          <article key={at}>
            {message.attachments.length ? <small>{message.attachments.map((item) => item.name).join("、")}</small> : null}
            <RichText value={message.doc} />
          </article>
        )) : <p>发出的消息会出现在这里。试试粘贴图片、拖进文件、粘贴一大段文字，或空着按上键取回上一条。</p>}
      </div>
      <Composer
        value={doc}
        onValueChange={setDoc}
        onSend={send}
        busy={busy}
        onStop={() => {
          setBusy(false);
          say("停止", "");
        }}
        attachments={attachments}
        references={references}
        onRemoveReference={(id) => setReferences((last) => last.filter((one) => one.id !== id))}
        queue={queue}
        onQueueRemove={(id) => setQueue((last) => last.filter((one) => one.id !== id))}
        onQueueEdit={(id) => {
          const message = waiting.current.get(id);
          setQueue((last) => last.filter((one) => one.id !== id));
          if (message) setDoc(message.doc);
        }}
        history={sent.map((message) => message.doc)}
        triggers={triggers}
        sendOn={byEnter ? "enter" : "mod-enter"}
        limit={4000}
        longPaste={1200}
        start={<><Select look="quiet" size="sm" aria-label="模型" searchable={false} listWidth={300} placement="top-start" options={models} defaultValue="deep" /><Select look="quiet" size="sm" aria-label="权限" searchable={false} placement="top-start" options={[{ value: "ask", label: "每次都问" }, { value: "edit", label: "可以改文件" }]} defaultValue="ask" /></>}
      />
      <Composer onSend={() => undefined} disabled disabledReason="正在重新连接…" />
    </div>
  );
}

interface Item {
  id: string;
  name: string;
  note: string;
}

const stock: Item[] = ["秋季改版", "登录页重写", "表单规范", "发布脚本", "评测报告", "图标整理", "旧版迁移", "访客统计", "帮助文档", "夜间配色", "输入法回归", "长列表"].map((name, at) => ({
  id: `t${at}`, name, note: ["进行中", "等我处理", "已完成"][at % 3]!,
}));

export function SelectionDemo() {
  const say = useSay();
  const [items, setItems] = useState(stock);
  const [picked, setPicked] = useState<string[]>([]);
  const remove = (keys: readonly string[]) => {
    setItems((last) => last.filter((item) => !keys.includes(item.id)));
    setPicked([]);
    say("归档", keys.length);
  };
  return (
    <div className="du-forms-demo-grid">
      <Block title="列表多选" about="点选、Ctrl 加减、Shift 连选、Ctrl A 全选、Esc 清空、Delete 归档。">
        <SelectableList
          aria-label="任务"
          className="du-forms-demo-tall"
          items={items}
          keyOf={idOf}
          nameOf={(item) => item.name}
          disabledOf={(item) => item.name === "旧版迁移"}
          value={picked}
          onValueChange={(value, meta) => {
            setPicked(value);
            say("选中的任务", value.length, meta);
          }}
          onOpen={(key) => say("打开", key)}
          onDelete={remove}
          actions={(selection) => <Button size="sm" onClick={() => remove(selection.value)}>归档</Button>}
          empty={<span>都归档了。<TextButton onClick={() => setItems(stock)}>放回来</TextButton></span>}
          renderItem={(item) => <><span className="du-forms-demo-name">{item.name}</span><small>{item.name === "旧版迁移" ? "已锁定" : item.note}</small></>}
        />
      </Block>
      <Block title="网格框选" about="在空白处按下拖出一个框。">
        <SelectableList
          aria-label="素材"
          className="du-forms-demo-tall"
          layout="grid"
          marquee
          items={stock}
          keyOf={idOf}
          nameOf={(item) => item.name}
          actions={() => null}
          onValueChange={(value, meta) => say("框选", value.length, meta)}
          renderItem={(item) => <><i className="du-forms-demo-swatch" style={{ background: `var(--du-hue-${(Number(item.id.slice(1)) % 8) + 1}-soft)` }} /><small>{item.name}</small></>}
        />
      </Block>
    </div>
  );
}

const idOf = (item: Item) => item.id;
