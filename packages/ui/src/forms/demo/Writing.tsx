import { RichText } from "../rich/RichText.tsx";
import { useEffect, useMemo, useRef, useState } from "react";
import { Button, TextButton } from "../../foundation/Button.tsx";
import { AttachmentEditor, blockCommands, commandTrigger, emptyDoc, Field, formsWords, mentionTrigger, RichEditor, Segmented, SelectableList, toMarkdown } from "../index.ts";
import type { Attachment, Doc, Trigger } from "../index.ts";
import { inferKind } from "../../files/format.ts";
import { moveItem, newId } from "../core/base.ts";
import { files, makePicture, pause, people, sample } from "./data.ts";
import { Block, useSay } from "./Parts.tsx";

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
      onSelect: (option, { store, from }) => store.mention({ kind: option.value.includes(".") ? "file" : "person", id: option.value, label: option.label }, from),
    },
    commandTrigger([
      { value: "review", label: "审阅改动", description: "逐个文件看一遍", group: "命令", keywords: ["review"], run: ({ store }) => store.insert("请审阅当前的改动：") },
      { value: "log", label: "记一笔", group: "命令", run: () => say("命令", "记一笔") },
      ...blockCommands(formsWords.zh),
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
            onOpenLink={(href) => say("打开链接", href)}
            toolbar
            value={doc}
            onChange={(next) => {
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
        <Segmented aria-label="显示方式" size="sm" value={view} onChange={setView} options={[{ value: "look", label: "显示" }, { value: "source", label: "Markdown" }]} />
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

const sorts = /\.(md|txt|csv)$/i;

/** 附件的清单由宿主拿着。这里只放在内存里，送过去的进展是装出来的。 */
function useAttached(initial: () => Promise<File[]>, running = false) {
  const [items, setItems] = useState<Attachment[]>([]), seeded = useRef(false);
  const turn = async (file: File, id = newId("a")): Promise<Attachment> => ({
    id, name: file.name, size: file.size, type: file.type, kind: inferKind(file.name, file.type), file, ...(file.type.startsWith("image/") ? { url: URL.createObjectURL(file) } : {}), ...(sorts.test(file.name) ? { text: await file.text() } : {}),
  });
  const change = (id: string, next: Partial<Attachment>) => setItems((last) => last.map((one) => (one.id === id ? { ...one, ...next } : one)));
  const add = async (files: File[]) => { const made = await Promise.all(files.map((file) => turn(file))); setItems((last) => [...last, ...made]); };
  useEffect(() => {
    if (seeded.current) return;
    seeded.current = true;
    void initial().then(add).then(() => { if (running) setItems((last) => last.map((one, at) => (at === 1 ? { ...one, state: "running", progress: 0.4 } : at === 3 ? { ...one, state: "failed", error: "网络断开了，已传的部分会接着用" } : one))); });
  });
  return {
    items, onAdd: (files: File[]) => void add(files), onRemove: (id: string) => setItems((last) => last.filter((one) => one.id !== id)), onRename: (id: string, name: string) => change(id, { name }), onCaption: (id: string, caption: string) => change(id, { caption }),
    onMove: (from: number, to: number) => setItems((last) => moveItem(last, from, to)), onReplace: (id: string, file: File) => void turn(file, id).then((next) => change(id, next)),
    onRetry: (id: string) => change(id, { state: "running", progress: 0.4, error: undefined }), onPause: (id: string) => change(id, { state: "paused" }),
  };
}

export function AttachDemo() {
  const [layout, setLayout] = useState<"list" | "grid">("list");
  const { onCaption, ...first } = useAttached(async () => [
    await makePicture("窗外.png"), await makePicture("傍晚.png", 262), new File(["# 会议记录\n\n- 先做表单\n- 周五之前给第一版\n"], "会议记录.md", { type: "text/markdown" }), new File([new Uint8Array(900_000)], "周会录音.m4a", { type: "audio/mp4" }),
  ], true);
  const { onCaption: _, ...plain } = useAttached(async () => []);
  return (
    <div className="du-forms-demo-grid">
      <Block title="附件编辑" about="改名、写说明、排序、裁图、改文本、暂停与重试。清单由宿主拿着。" wide>
        <div className="du-forms-demo-line"><Segmented aria-label="排列" size="sm" value={layout} onChange={setLayout} options={[{ value: "list", label: "列表" }, { value: "grid", label: "网格" }]} /></div>
        <AttachmentEditor {...first} layout={layout} onCaption={layout === "list" ? onCaption : undefined} maxSize={20 * 1024 * 1024} maxFiles={8} aria-label="项目附件" />
      </Block>
      <Block title="有限制"><Field label="封面与说明" group><AttachmentEditor {...plain} accept=".md,.txt,image/*" maxSize={512 * 1024} maxFiles={3} /></Field></Block>
      <Block title="停用"><Field label="附件" group disabled><AttachmentEditor {...plain} /></Field></Block>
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
          onChange={(value, meta) => {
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
          onChange={(value, meta) => say("框选", value.length, meta)}
          renderItem={(item) => <><i className="du-forms-demo-swatch" style={{ background: `var(--du-hue-${(Number(item.id.slice(1)) % 8) + 1}-soft)` }} /><small>{item.name}</small></>}
        />
      </Block>
    </div>
  );
}

const idOf = (item: Item) => item.id;
