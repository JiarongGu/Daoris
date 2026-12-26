import type { Meta } from "@storybook/react-vite";
import type { ReactNode } from "react";
import { DateField, TimeField } from "../../src/calendar/index.ts";
import { ActorName } from "../../src/context/parts/Basics.tsx";
import { ParticipantMark, ParticipantName } from "../../src/conversation/index.ts";
import { StateMark as RunStateMark } from "../../src/conversation/parts/StateMark.tsx";
import { Byline } from "../../src/documents/annotate/Comments.tsx";
import { Checkbox, Combobox, Field, InlineEdit, MultiSelect, NumberField, PasswordField, RadioGroup, SearchField, Segmented, Select, Switch, TextArea, TextField, TokenField } from "../../src/forms/index.ts";
import { Banner, Button, Callout, Card, Disclosure, Empty, ErrorState, Facts, InlineMessage, Person, PickedBar, SectionHead, SkeletonRows, Stat, StateMark, Surface, type Tone, type WorkState } from "../../src/foundation/index.ts";
import { LinkStatus } from "../../src/identity/index.ts";
import { Breadcrumbs, Menu, MenuButton, Pagination, Steps, TabStrip, type MenuEntryList } from "../../src/navigation/index.ts";
import { PhaseMark, PhaseTag } from "../../src/operations/index.ts";
import { PersonLine } from "../../src/workspace/index.ts";
import { Lines, resting, Table } from "./Table.tsx";

export default { title: "分子/总页", id: "molecules" } satisfies Meta;

const nothing = () => {};
const cities = ["上海", "南京", "苏州"].map((name) => ({ value: name, label: name }));
const states = [...resting.filter(({ name }) => name !== "按下"), { name: "出错" }, { name: "提醒" }, { name: "只读" }, { name: "停用" }, { name: "进行中" }];
const fields = (draw: () => ReactNode) => [{ help: "一句说明" }, { help: "一句说明" }, { help: "一句说明" }, { error: "这里要改" }, { warning: "想清楚再填" }, { readOnly: true, help: "一句说明" }, { disabled: true, help: "一句说明" }, { busy: true, help: "一句说明" }]
  .map((props, at) => <Field key={at} label="名字" className="du-overview-field" {...props}>{draw()}</Field>);
const own = (draw: (props: { error?: string; readOnly?: true; disabled?: true; help: string }) => ReactNode) => [{}, {}, {}, { error: "这里要改" }, undefined, { readOnly: true as const }, { disabled: true as const }].map((props) => props && draw({ help: "一句说明", ...props }));

const cards = [...resting, { name: "选中" }, { name: "停用" }];
const entries: MenuEntryList = [
  { id: "open", label: "打开", icon: "folder", shortcut: "enter", onSelect: nothing }, { id: "name", label: "改名", icon: "edit", shortcut: "f2", onSelect: nothing },
  { id: "share", label: "分享", icon: "people", description: "给一起做的人看", onSelect: nothing }, { id: "wrap", label: "自动换行", checked: true, onSelect: nothing },
  { id: "more", label: "移到", icon: "arrowRight", entries: [{ id: "a", label: "资料", onSelect: nothing }] }, { type: "separator" },
  { id: "why", label: "合并", icon: "layers", disabledReason: "先选两项", onSelect: nothing }, { id: "remove", label: "删除", icon: "trash", danger: true, onSelect: nothing },
];
const tones: Tone[] = ["neutral", "accent", "success", "warning", "danger", "info"];
const tabs = [{ id: "a", label: "对话" }, { id: "b", label: "改动", badge: 3 }, { id: "c", label: "没存的", dirty: true }, { id: "d", label: "在忙", busy: true }, { id: "e", label: "停用", disabled: true }];

export const Molecules = {
  name: "总页",
  render: () => (
    <div className="du-overview">
      <Lines title="菜单里的一项" rows={[
        ["", <div className="du-overview-menu"><Menu label="更多" open onOpenChange={nothing} entries={entries} trigger={<Button end="chevronDown">更多</Button>} /></div>],
      ]} />
      <Table title="字段" columns={states} rows={[
        ["写字", ...fields(() => <TextField defaultValue="春季计划" clearable />)],
        ["搜索", ...fields(() => <SearchField defaultValue="春季" />)],
        ["数字", ...fields(() => <NumberField defaultValue={12} suffix="天" />)],
        ["密码", ...fields(() => <PasswordField defaultValue="secret" />)],
        ["挑一个", ...fields(() => <Select options={cities} defaultValue="上海" />)],
        ["挑几个", ...fields(() => <MultiSelect options={cities} defaultValue={["上海"]} />)],
        ["边写边挑", ...fields(() => <Combobox options={cities} defaultValue="上海" />)],
        ["几个词", ...fields(() => <TokenField defaultValue={["设计"]} />)],
        ["几行", ...fields(() => <TextArea defaultValue="第一行" minRows={2} />)],
        ["日期", ...own((props) => <DateField className="du-overview-field" label="名字" defaultValue="2026-03-20" {...props} />)],
        ["时刻", ...own((props) => <TimeField className="du-overview-field" label="名字" defaultValue="09:30" {...props} />)],
      ]} />
      <Lines title="同一档一样高" rows={(["sm", "md", "lg"] as const).map((size) => [size, <>
        {[<TextField key="a" size={size} aria-label="写字" defaultValue="春季" />, <SearchField key="b" size={size} />, <NumberField key="c" size={size} aria-label="数字" defaultValue={12} />, <Select key="d" size={size} aria-label="挑一个" options={cities} defaultValue="上海" />,
          <DateField key="e" size={size} label="日期" hideLabel defaultValue="2026-03-20" />].map((one) => <span key={one.key} className="du-overview-field">{one}</span>)}
        <Segmented size={size} aria-label="几段选一" value="a" onChange={nothing} options={[{ value: "a", label: "列表" }, { value: "b", label: "网格" }]} /><MenuButton size={size} entries={entries}>更多</MenuButton><Button size={size}>按钮</Button>
      </>] as const)} />
      <Lines title="选一个、选几个" rows={[
        ["勾选", <><Checkbox label="记住我" defaultChecked /><Checkbox label="带说明的" description="下次不再问" /><Checkbox label="半选" mixed /><Checkbox label="停用" disabled defaultChecked /><Checkbox label="说得出原因" disabledReason="先登录" /></>],
        ["开关", <><Switch label="联网" defaultChecked /><Switch label="带说明的" description="只在接着电源时" /><Switch label="停用" disabled /><Switch label="说得出原因" disabledReason="没有找到麦克风" /></>],
        ["几条里选一", <RadioGroup aria-label="几条里选一" defaultValue="a" layout="inline" options={[{ value: "a", label: "自动" }, { value: "b", label: "每次问我" }, { value: "c", label: "停用", disabled: true }]} />],
        ["几张卡里选一", <RadioGroup aria-label="几张卡里选一" defaultValue="a" layout="cards" columns={3} options={[{ value: "a", label: "轻快", description: "日常问答", icon: "bolt" }, { value: "b", label: "均衡", description: "大多数工作", note: "推荐" }, { value: "c", label: "停用", description: "今天用完了", disabledReason: "明天恢复" }]} />],
      ]} />
      <Lines title="同一个人，在各组里" rows={[
        ["人", <><Person name="苏眠" details={["策展"]} /><ParticipantMark who={{ id: "su", name: "苏眠", kind: "person", role: "策展" }} /><ParticipantName who={{ id: "su", name: "苏眠", kind: "person", role: "策展" }} /><PersonLine person={{ id: "su", name: "苏眠", role: "策展" }} /><ActorName actor={{ id: "su", name: "苏眠", role: "策展" }} role /><Byline person={{ id: "su", name: "苏眠", role: "策展" }} /></>],
        ["智能体", <><Person name="校对" details={["助手"]} /><ParticipantMark who={{ id: "check", name: "校对", role: "助手" }} /><ParticipantName who={{ id: "check", name: "校对", role: "助手" }} /><PersonLine person={{ id: "check", name: "校对", kind: "agent", role: "助手" }} /><ActorName actor={{ id: "check", name: "校对", kind: "agent", role: "助手" }} role /><Byline person={{ id: "check", name: "校对", kind: "agent", role: "助手" }} /></>],
      ]} />
      <Table title="同一种处境，在各组里" columns={(["排队", "进行中", "等人", "完成", "失败", "停下"]).map((name) => ({ name }))} rows={[
        ["记号", ...(["queued", "running", "waiting", "done", "failed", "cancelled"] satisfies WorkState[]).map((state) => <StateMark key={state} state={state} />)],
        ["对话", ...(["queued", "running", "needs-you", "done", "failed", "stopped"] as const).map((state) => <RunStateMark key={state} state={state} label size="md" />)],
        ["运行", ...(["queued", "running", "waiting", "done", "failed", "stopped"] as const).map((phase) => <span key={phase}><PhaseMark phase={phase} /> <PhaseTag phase={phase} /></span>)],
        ["连接", ...(["unchecked", "signing-in", "expired", "ready", "failed", "off"] as const).map((state) => <LinkStatus key={state} state={state} />)],
      ]} />
      <Table title="卡片" columns={cards} rows={[
        ["能打开", ...[{}, {}, {}, {}, { selected: true }, { disabled: true }].map((props, at) => <Card key={at} style={{ width: 176 }} title="首页改版" description="三处入口合成一处" icon="folder" onPress={nothing} {...props} />)],
        ["小的", ...[{}, {}, {}, {}, { selected: true }, { disabled: true }].map((props, at) => <Card key={at} style={{ width: 176 }} size="sm" title="首页改版" description="三处入口合成一处" onPress={nothing} {...props} />)],
      ]} />
      <Lines title="提醒" rows={[
        ["一段", tones.map((tone) => <Callout key={tone} tone={tone} title={tone} style={{ width: 300 }} onRetry={tone === "danger" ? nothing : undefined}>说清出了什么事，给下一步。</Callout>)],
        ["一条", tones.map((tone) => <Callout key={tone} size="sm" tone={tone} style={{ width: 300 }} onDismiss={nothing}>说清出了什么事。</Callout>)],
        ["一句", tones.map((tone) => <InlineMessage key={tone} tone={tone} live={false}>{tone}</InlineMessage>)],
        ["横在顶上", <span style={{ flex: 1 }}>{tones.map((tone) => <Banner key={tone} tone={tone} onDismiss={nothing}>说的是整个应用的处境。</Banner>)}</span>],
      ]} />
      <Lines title="没有内容、没取到、还没到" rows={[
        ["一块里", <><Surface style={{ width: 300 }}><Empty icon="folder" title="还没有文件" description="拖进来，或从电脑里选。" actions={<Button size="sm">选文件</Button>} /></Surface><Surface style={{ width: 300 }}><ErrorState title="没有取回来" description="网络断开了。" onRetry={nothing} /></Surface><Surface style={{ width: 300 }}><SkeletonRows rows={3} /></Surface></>],
        ["一行", <><Empty layout="line" icon="folder" title="还没有文件" /><Empty layout="line" tone="danger" icon="alert" title="没有取回来" /><Empty layout="line" busy title="正在读取" /></>],
      ]} />
      <Lines title="标签页、路径、步骤" rows={[
        ...(["line", "soft", "segment", "document"] as const).map((variant) => [variant, <TabStrip key={variant} variant={variant} label={variant} value="a" onChange={nothing} items={tabs} {...(variant === "document" ? { onClose: nothing } : {})} />] as const),
        ["路径", <Breadcrumbs items={[{ id: "a", label: "资料", icon: "folder", onSelect: nothing }, { id: "b", label: "春季", onSelect: nothing }, { id: "c", label: "场地图.pdf" }]} />],
        ["第几页", <Pagination page={3} pageSize={20} total={400} onPageChange={nothing} />],
        ["第几步", <Steps style={{ flex: 1 }} label="第几步" current="b" items={[{ id: "a", label: "填配置", state: "done" }, { id: "b", label: "选权限" }, { id: "c", label: "登录" }, { id: "d", label: "检查", state: "failed" }]} />],
      ]} />
      <Lines title="展开、开头、事实" rows={[
        ["展开", <><Disclosure title="单独一条" style={{ width: 300 }}>里面的话</Disclosure><Disclosure variant="boxed" icon="folder" title="有框的" end="3 项" style={{ width: 300 }}>里面的话</Disclosure><Disclosure variant="boxed" defaultOpen title="打开的" style={{ width: 300 }}>里面的话</Disclosure></>],
        ["一段的开头", <div style={{ flex: 1 }}><SectionHead icon="folder" title="资料" description="项目里的每次对话都能用。" actions={<Button size="sm">添加</Button>} /></div>],
        ["改名字", <><InlineEdit value="春季计划" label="名字" onCommit={nothing} /><InlineEdit value="春季计划" label="名字" editing onCommit={nothing} /></>],
        ["事实", <Facts style={{ width: 300 }} items={[{ term: "状态", value: <StateMark state="done" /> }, { term: "位置", value: "资料/春季", copy: true }]} />],
        ["选中几项之后", <><PickedBar style={{ width: 380 }} text="已选 3 项" onClear={nothing}><Button size="sm" variant="ghost">移动</Button><Button size="sm" variant="ghost" tone="danger">删除</Button></PickedBar><PickedBar floating text="已选 3 项" onClear={nothing}><Button size="sm" variant="ghost">归档</Button></PickedBar></>],
        ["数字", <><Stat label="完成的任务" value="128" change="12%" trend="up" tone="success" /><Stat label="失败" value="4" change="2" trend="up" tone="danger" /></>],
      ]} />
    </div>
  ),
};
