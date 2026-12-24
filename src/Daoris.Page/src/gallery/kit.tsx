import { useState, type ReactNode } from "react";
import { TerminalView } from "@daoris/ui/developer";
import { Button as Act, chinese, english, IconButton as ActIcon, WordsProvider } from "@daoris/ui/foundation";
import { enLabels, Menu, MenuCheckItem, MenuItem, MenuRadioGroup, MenuRadioItem, MenuSection, MenuSeparator, NavigationProvider, Popover, zhLabels } from "@daoris/ui/navigation";
import { PromptProvider, RunPicker, type RunChoice } from "@daoris/ui/prompt";
import { lang, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, Copy, Download, FilePick, IconButton } from "../atoms/button.tsx";
import { CodeBlock } from "../atoms/code.tsx";
import { DiffView } from "../atoms/diff.tsx";
import { EditorFrame } from "../atoms/editor.tsx";
import { Check, Choice, Field } from "../atoms/field.tsx";
import { Icon, iconNames } from "../atoms/icon.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Timeline } from "../atoms/timeline.tsx";
import { Facts, Fold } from "../molecules/facts.tsx";
import { Item } from "../molecules/item.tsx";
import { Empty, Failed, Loading, Notice } from "../molecules/notice.tsx";
import { Section } from "../molecules/section.tsx";
import { Segments, Tabs } from "../molecules/tabs.tsx";
import { Charts } from "./charts.tsx";
import { described, efforts } from "./models.ts";
import { held } from "./row.ts";

// The kit shows the window's own components, never a copy of one: what looks wrong here is wrong in the window. Its sample words are work a person
// might really hand over, in the language of the frame.
const words = <T,>(en: T, zh: T) => lang === "en" ? en : zh;
const nothing = () => {};
const at = held;

function Shown({ title, children }: { title: string; children: ReactNode }) {
  return <Section title={title}>{children}</Section>;
}

function Controls() {
  const [busy, send] = useState(false);
  const [presses, count] = useState(0);
  const [choice, choose] = useState("ask");
  const [tab, show] = useState("file");
  const [changed, only] = useState(true);
  const verdict = (value: string) => ({ allow: words("Allow", "允许"), ask: words("Ask first", "先问我"), refuse: words("Refuse", "拒绝") })[value]!;
  return <>
    <Shown title={words("Buttons", "按钮")}>
      <Box layout="toolbar">
        <Button variant="primary">{words("Start the work", "开始工作")}</Button>
        <Button>{words("Save for later", "留到以后")}</Button>
        <Button variant="ghost">{words("Open the conversation", "打开对话")}</Button>
        <Button variant="danger">{words("Stop", "停止")}</Button>
      </Box>
      <Box layout="toolbar">
        <Button variant="primary" disabled title={words("Say what you would like first", "先写下想做什么")}>{words("Start the work", "开始工作")}</Button>
        <Button disabled>{words("Save for later", "留到以后")}</Button>
        <Button variant="ghost" disabled>{words("Open the conversation", "打开对话")}</Button>
      </Box>
      <Box layout="toolbar" data-kit="busy">
        <Button command="busy" variant="primary" busy={busy} onClick={() => { send(true); count(presses + 1); }}>{ui("press.send")}</Button>
        <Button disabled={!busy} onClick={() => send(false)}>{words("Let it settle", "让它完成")}</Button>
        <Text tone="caption">{words("Presses taken", "收到的次数")} · {presses}</Text>
      </Box>
      <Box layout="toolbar">
        <IconButton icon="plus" label={words("New task", "新任务")} />
        <IconButton icon="refresh" label={ui("press.refresh")} variant="default" />
        <IconButton small icon="more" label={words("More", "更多")} />
        <IconButton icon="remove" label={ui("roles.remove")} disabled />
        <Copy text={words("A one-page summary", "一页摘要")} />
        <FilePick pick={nothing}>{ui("materials.add")}</FilePick>
        <Download name="summary.txt" text={words("A one-page summary", "一页摘要")}>{ui("tasks.download")}</Download>
      </Box>
    </Shown>
    <Shown title={words("Choices side by side", "并排的选择")}>
      <Box layout="split">
        <Text>{words("Publish to the website", "发布到网站")}</Text>
        <Segments label={words("Publish to the website", "发布到网站")} options={["allow", "ask", "refuse"]} value={choice} display={verdict} choose={choose} />
      </Box>
      <Box layout="split">
        <Text>{words("While something else is saving", "其他设置正在保存时")}</Text>
        <Segments label={words("Locked", "锁定")} options={["allow", "ask", "refuse"]} value="ask" display={verdict} locked={ui("settings.saving")} choose={nothing} />
      </Box>
      <Box layout="toolbar"><Button aria-pressed={changed} onClick={() => only(!changed)}>{ui("settings.changed")}</Button></Box>
      <Tabs panel="kit-panel" label={ui("inspect.open")} options={["file", "changes", "terminal"]} value={tab} choose={show}
        display={key => ui(`inspect.${key as "file" | "changes" | "terminal"}`)} />
      <Box role="tabpanel" id="kit-panel" aria-labelledby={"kit-panel-" + tab} fill="sunken" padding="regular"><Text tone="muted">{ui(`inspect.${tab as "file" | "changes" | "terminal"}`)}</Text></Box>
    </Shown>
    <Shown title={words("Marks", "图标")}>
      <Box layout="form">{iconNames.map(name => <Box as="span" key={name} layout="toolbar"><Icon name={name} /><Text tone="caption">{name}</Text></Box>)}</Box>
      <Box layout="toolbar">{(["you", "live", "rest", "ok", "fail", "person", "move"] as const).map(kind =>
        <Box as="span" key={kind} layout="toolbar"><Signal kind={kind} /><Text tone="caption">{kind}</Text></Box>)}</Box>
    </Shown>
  </>;
}

function Fields() {
  const [brief, write] = useState(words("Turn these meeting notes into a one-page summary", "把这份会议记录整理成一页摘要"));
  const [name, rename] = useState("");
  const [maker, pick] = useState("orchard");
  const [query, search] = useState(words("greenhouse", "温室"));
  const [kept, keep] = useState(true);
  return <>
    <Shown title={words("One line", "单行")}>
      <Box layout="form">
        <Field label={words("Title", "标题")} value={brief} edit={write} />
        <Field label={words("Role", "角色")} value={name} hint={words("writer", "撰稿")} suggestions={["writer", "reader", "lead"]} edit={rename} />
      </Box>
      <Field label={words("Account name", "账号名称")} value="day" edit={nothing} problem={words("Another account already has this name.", "已有同名账号。")} />
      <Field label={words("Folder", "文件夹")} value="/work/garden" edit={nothing} code help={words("The agent reads and writes only here.", "智能体只在这里读写。")} />
      <Field search={() => {}} label={ui("searchAll")} value={query} edit={search} />
    </Shown>
    <Shown title={words("Many lines", "多行")}>
      <Field multiline lines={3} label={ui("brief")} hint={ui("home.example")} value={brief} edit={write} />
      <Field multiline code lines={3} label={words("Settings file", "设置文件")} value={'{\n  "theme": "dark"\n}'} edit={nothing} />
      <EditorFrame drop={ui("editor.drop")} tools={<FilePick quiet pick={nothing}>{ui("materials.add")}</FilePick>}
        actions={<Button variant="primary">{ui("press.send")}</Button>}>
        <Field multiline label={ui("message")} value="" edit={nothing} />
      </EditorFrame>
    </Shown>
    <Shown title={words("Known values", "已知的几个值")}>
      <Box layout="form">
        <Choice label={words("Maker", "厂家")} value={maker} edit={pick} options={["orchard", "meadow", { label: words("Not signed in", "未登录"), options: ["harbour"] }]}
          disabled={v => v === "harbour"} />
        <Choice label={words("Model", "模型")} value="summer" edit={nothing} options={["summer"]} problem={words("This account cannot use it.", "这个账号不能使用它。")} />
        <Choice compact label={ui("press.groupBy")} value="attention" edit={nothing} options={["attention", "repository"]} display={key => ui(key as "attention" | "repository")} />
      </Box>
      <Check checked={kept} edit={keep}><Text>{words("Tell me when work comes back", "有结果时通知我")}</Text></Check>
      <Check checked={false} edit={nothing} disabled><Text>{words("Needs an account first", "需要先登录账号")}</Text></Check>
    </Shown>
  </>;
}

function Floats() {
  const [pinned, pin] = useState(true);
  const [name, rename] = useState(words("Planting calendar", "种植日历"));
  const [last, did] = useState(""), [order, sort] = useState("new");
  return <>
    <Shown title={words("A menu of acts", "操作菜单")}>
      <Box layout="split">
        <Menu label={ui("sessionOptions", { title: name })} trigger={<ActIcon variant="ghost" icon="more" data-command="kit-menu" label={ui("sessionOptions", { title: name })} />}>
          <MenuCheckItem icon="pin" checked={pinned} onCheckedChange={pin}>{ui("press.pin")}</MenuCheckItem>
          <MenuItem icon="edit" shortcut="F2" onSelect={() => did("rename")}>{ui("press.rename")}</MenuItem>
          <MenuItem icon="archive" onSelect={() => did("archive")}>{ui("press.archive")}</MenuItem>
          <MenuSection label={words("Another maker", "交给另一厂家")}>
            <MenuItem trailing={words("Ready", "可用")} onSelect={() => did("meadow")}>meadow</MenuItem>
            <MenuItem trailing={words("Not signed in", "未登录")} disabled onSelect={() => did("harbour")}>harbour</MenuItem>
          </MenuSection>
          <MenuSeparator />
          <MenuItem icon="trash" danger onSelect={() => did("remove")}>{ui("roles.remove")}</MenuItem>
        </Menu>
        <Text tone="caption">{words("Last act", "最近一次")} · {last || "–"}</Text>
        <Menu align="end" label={words("Sort", "排序")} trigger={<Act variant="ghost" trailing="chevronDown" data-command="kit-end">{words("Newest first", "最新在前")}</Act>}>
          <MenuRadioGroup value={order} onValueChange={sort}>
            <MenuRadioItem value="new">{words("Newest first", "最新在前")}</MenuRadioItem>
            <MenuRadioItem value="old">{words("Oldest first", "最早在前")}</MenuRadioItem>
          </MenuRadioGroup>
        </Menu>
      </Box>
    </Shown>
    <Shown title={words("A few fields", "几个字段")}>
      <Box layout="toolbar">
        <Popover title={ui("press.rename")} trigger={<Act variant="ghost" data-command="kit-dialog">{ui("press.rename")}</Act>}>
          <Box data-page-slot="" layout="stack"><Field label={ui("press.rename")} value={name} edit={rename} /><Box layout="actions"><Button variant="primary">{ui("save")}</Button></Box></Box>
        </Popover>
      </Box>
    </Shown>
  </>;
}

function Lists() {
  const [here, visit] = useState("calendar");
  const row = (id: string, kind: "you" | "live" | "ok" | "rest", title: string, state: string, preview?: string) =>
    <Item key={id} current={here === id ? "page" : undefined} onClick={() => visit(id)} mark={<Signal kind={kind} />} title={title} trail={<Time brief iso={at} />}
      lines={[<Text tone={kind === "you" ? "attention" : "state"}>{state}</Text>, preview && <Text tone="preview">{preview}</Text>]} />;
  return <>
    <Section title={words("Rows", "列表行")} count={4} acts={<Button variant="ghost">{ui("show.more")}</Button>}>
      <Box>
        {row("calendar", "you", words("Planting calendar", "种植日历"), words("writer · asks which year to cover", "撰稿 · 想确认是哪一年"))}
        {row("notes", "live", words("Meeting notes, one page", "会议记录，一页"), words("writer · orchard at work, meadow reads next", "撰稿 · orchard 在写，随后由 meadow 核对"), words("I have the decisions. Now the open questions…", "决定已经整理好，正在看未定的问题……"))}
        {row("letter", "ok", words("A letter to the council", "给议会的信"), words("Read and accepted", "已核对通过"))}
        {row("old", "rest", words("A very long title that a narrow window has no room for, so it ends where the figure begins", "一个很长的标题，窄窗口放不下，所以到时间前面就收住"), words("Resting", "暂停中"))}
      </Box>
      <Item mark={<Icon name="file" />} title={<Text>notes/2026-04.md</Text>} onClick={nothing} acts={<IconButton small icon="more" label={words("More", "更多")} />} />
    </Section>
    <Shown title={words("What opens in place", "就地展开")}>
      <Fold summary={<><Text tone="strong">{ui("show.details")}</Text><Text tone="caption">orchard · apple</Text></>}>
        <Facts items={[[ui("model"), "apple"], [ui("effort"), ui("views.unreported")], [ui("usage"), "18,204 / 1,310"]]} />
      </Fold>
    </Shown>
    <Shown title={words("What happened", "经过")}>
      <Timeline label={words("What happened", "经过")} items={[
        { key: 1, mark: <Signal kind="person" />, body: <Text>{words("You asked for a one-page summary", "你要一页摘要")}</Text> },
        { key: 2, mark: <Signal kind="move" />, body: <Text>{words("orchard wrote it and handed it to meadow", "orchard 写好后交给 meadow")}</Text> },
        { key: 3, mark: <Signal kind="ok" />, body: <Text>{words("meadow read it and accepted it", "meadow 核对后通过")}</Text> },
      ]} />
    </Shown>
    <Shown title={words("Exact text", "原文")}>
      <TerminalView fit={16} label={ui("output")} text={"$ check links\n12 pages, 48 links\nall reachable"} />
      <CodeBlock path="calendar.ts" text={"export const lastFrost = \"04-12\";\nexport const sowOutside = (day: string) => day > lastFrost;\n"} />
      <DiffView path="april.md" patch={"@@ -1,3 +1,3 @@\n # April\n-Sow tomatoes outside\n+Sow tomatoes in the greenhouse\n"} send={{ label: ui("inspect.send"), run: nothing }} />
    </Shown>
  </>;
}

function States() {
  const refusal = { words: { key: "views.unavailable" } };
  return <>
    <Shown title={words("Reading", "文字")}>
      <Heading level={1}>{ui("home.ask")}</Heading>
      <Paragraph tone="read">{words("The greenhouse stays above eight degrees at night, so tomatoes can go in from the second week of April. Beans wait until the soil outside has warmed.",
        "温室夜里保持在八度以上，番茄四月第二周就可以移进去。豆子要等室外土温回升，再直接播种。")}</Paragraph>
      <Paragraph tone="soft">{words("Written by orchard, read by meadow.", "由 orchard 撰写，meadow 核对。")}</Paragraph>
      <Text>{words("Run ", "运行 ")}<Text tone="code">npm test</Text>{words(" before handing it back.", " 之后再交回。")}</Text>
      <Box layout="toolbar">{(["soft", "muted", "caption", "live", "ok", "attention", "fail"] as const).map(tone => <Text key={tone} tone={tone}>{tone}</Text>)}</Box>
    </Shown>
    <Shown title={words("On its way, empty, failed", "加载、空、失败")}>
      <Loading />
      <Loading>{ui("views.replaying")}</Loading>
      <Empty>{ui("noResults")}</Empty>
      <Empty detail={ui("home.hint")} acts={<Button>{ui("tasks.new")}</Button>}>{ui("empty")}</Empty>
      <Failed refusal={refusal} retry={nothing} />
    </Shown>
    <Shown title={words("Worth knowing before going on", "继续之前要知道的")}>
      <Notice>{words("Changes apply to work that starts from now on.", "改动从之后开始的工作起生效。")}</Notice>
      <Notice tone="attention" title={words("Two edits to the same setting", "同一设置有两处改动")} acts={<Button>{ui("settings.keep")}</Button>}>
        <Text>{words("Another window saved “spring” while you were writing.", "你编辑时，另一个窗口保存了「春天」。")}</Text>
      </Notice>
      <Notice tone="ok">{ui("settings.saved")}</Notice>
      <Notice tone="fail" title={words("The result could not be kept", "结果没能保存")}><Text>{words("The disk is full.", "磁盘已满。")}</Text></Notice>
    </Shown>
    <Shown title={words("Surfaces", "层次")}>
      <Box layout="form">
        <Box layout="panel"><Text tone="muted">{words("A group of its own", "独立的一组")}</Text></Box>
        <Box layout="panel" tone="prompt"><Text tone="strong">{words("Waits for you", "等你决定")}</Text></Box>
        <Box fill="sunken" padding="regular"><Text tone="muted">{words("Quoted or exact", "引用或原文")}</Text></Box>
      </Box>
    </Shown>
  </>;
}

const pages = { "kit-controls": Controls, "kit-fields": Fields, "kit-floating": Floats, "kit-lists": Lists, "kit-states": States, "kit-charts": Charts, "kit-models": Models };

function Models() {
  const [run, choose] = useState<RunChoice>({ model: "orchard/summer-5.1", effort: "max", account: "work" });
  return <Shown title={words("Model, effort and account", "模型、推理强度和账号")}>
    <Box layout="toolbar"><RunPicker models={described} efforts={efforts} recent={["orchard/summer-5.1", "meadow/spring", "brook/rain-5.1"]} value={run} onChange={choose}
      accounts={[{ id: "work", name: words("Work", "工作"), maker: "Orchard", state: "ready" }, { id: "lab", name: words("Lab", "实验"), maker: "Orchard", state: "ready" }, { id: "home", name: words("Home", "个人"), maker: "Meadow", state: "limited" }]} /></Box>
    <Box data-kit="run"><Text tone="caption">{JSON.stringify(run)}</Text></Box>
  </Shown>;
}

export function Kit({ id }: { id: string }) {
  const Page = pages[id as keyof typeof pages];
  return <WordsProvider words={words(english, chinese)}><NavigationProvider labels={words(enLabels, zhLabels)}><PromptProvider locale={lang}>
    <Box as="main" scroll tabIndex={-1}><Box column="regular"><Page /></Box></Box>
  </PromptProvider></NavigationProvider></WordsProvider>;
}
