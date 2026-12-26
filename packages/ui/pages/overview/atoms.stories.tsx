import type { Meta } from "@storybook/react-vite";
import type { ReactNode } from "react";
import {
  Aspect, Area, Avatar, AvatarGroup, Badge, Button, Center, ChangeCount, CheckInput, Chip, Container, CopyButton, Counter, Divider, Heading, Icon, IconButton, InlineCode, Input, Link, MeterTrack, NativeSelect,
  ProgressBar, ProgressRing, RangeInput, Row, Segments, Shortcut, Skeleton, SkipLink, Spacer, Spinner, Stack, StateMark, StatusDot, Surface, SwitchMark, Tag, Text, TextButton, ThemeProvider, ThemeScope, ThemeSwitch, TypingDots,
  type ButtonLook, type IconName, type Tone, type WorkState,
} from "../../src/foundation/index.ts";
import { Lines, resting, Table } from "./Table.tsx";

export default { title: "原子/总页", id: "atoms" } satisfies Meta;

const nothing = () => {};
const looks: [string, ButtonLook][] = [
  ["实心", { variant: "solid" }], ["实心，墨色", { variant: "solid", tone: "neutral" }], ["实心，危险", { variant: "solid", tone: "danger" }],
  ["描边", {}], ["描边，主色", { tone: "accent" }], ["描边，危险", { tone: "danger" }],
  ["软底", { variant: "soft" }], ["软底，主色", { variant: "soft", tone: "accent" }], ["无底", { variant: "ghost" }], ["无底，危险", { variant: "ghost", tone: "danger" }], ["浮起", { variant: "raised" }],
];
const acting = [...resting, { name: "按着" }, { name: "进行中" }, { name: "停用" }];
const each = (draw: (props: { "aria-pressed"?: true; busy?: true; disabled?: true }) => ReactNode) => [{}, {}, {}, {}, { "aria-pressed": true }, { busy: true }, { disabled: true }].map((props) => draw(props as { disabled?: true }));

const writing = [...resting.filter(({ name }) => name !== "按下"), { name: "有字" }, { name: "出错" }, { name: "只读" }, { name: "停用" }];
const boxes = [{ placeholder: "写点什么" }, { placeholder: "写点什么" }, { placeholder: "写点什么" }, { defaultValue: "写好的字" }, { defaultValue: "写错的字", "aria-invalid": true }, { defaultValue: "只能看", readOnly: true }, { defaultValue: "不能用", disabled: true }] as const;

const checks = [...resting, { name: "选中" }, { name: "选中，悬停", force: "hover" }, { name: "半选" }, { name: "停用" }, { name: "停用，选中" }];
const picks = [{}, {}, {}, {}, { defaultChecked: true }, { defaultChecked: true }, { mixed: true }, { disabled: true }, { disabled: true, defaultChecked: true }] as const;

const sizes = ["xs", "sm", "md", "lg"] as const, tones: Tone[] = ["neutral", "accent", "success", "warning", "danger", "info"];
const states: WorkState[] = ["draft", "queued", "running", "waiting", "paused", "done", "failed", "cancelled"];
const icons: IconName[] = ["plus", "close", "check", "search", "settings", "folder", "file", "chat", "agent", "person", "people", "terminal", "globe", "bell", "pin", "trash", "download", "refresh", "warning", "alert", "success", "clock", "lock", "sparkle"];

export const Atoms = {
  name: "总页",
  render: () => (
    <div className="du-overview">
      <Table title="按钮" columns={acting} rows={[
        ...looks.map(([name, look]) => [name, ...each((props) => <Button {...look} {...props}>保存</Button>)] as const),
        ["只有图标", ...each(({ "aria-pressed": pressed, ...props }) => <IconButton icon="settings" label="设置" pressed={pressed} {...props} />)],
        ["只有图标，描边", ...each(({ "aria-pressed": pressed, ...props }) => <IconButton variant="outline" icon="settings" label="设置" pressed={pressed} {...props} />)],
        ["只有图标，圆的", ...each(({ "aria-pressed": pressed, ...props }) => <IconButton variant="solid" round icon="arrowUp" label="发送" pressed={pressed} {...props} />)],
        ["一句话", ...each(({ "aria-pressed": _, ...props }) => <TextButton {...props}>管理</TextButton>)],
        ["一小枚", ...each(({ busy: _, ...props }) => <Chip icon="folder" {...props}>项目</Chip>)],
        ["一小枚，选中", ...each(({ busy: _, "aria-pressed": __, ...props }) => <Chip icon="folder" selected {...props}>项目</Chip>)],
      ]} />
      <Table title="输入框" columns={writing} rows={[
        ["一行", ...boxes.map((props, at) => <Input key={at} className="du-overview-field" aria-label="一行" {...props} />)],
        ["几行", ...boxes.map((props, at) => <Area key={at} className="du-overview-field" aria-label="几行" minRows={2} {...props} />)],
        ["挑一个", ...boxes.map((props, at) => <NativeSelect key={at} className="du-overview-field" aria-label="挑一个" disabled={"disabled" in props} aria-invalid={"aria-invalid" in props || undefined} options={[{ value: "a", label: "上海" }, { value: "b", label: "南京" }]} />)],
        ["拖一拖", ...boxes.map((props, at) => <RangeInput key={at} className="du-overview-field" aria-label="拖一拖" defaultValue={40} disabled={"disabled" in props} />)],
      ]} />
      <Table title="勾选" columns={checks} rows={[
        ["方框", ...picks.map((props, at) => <CheckInput key={at} aria-label="方框" {...props} />)],
        ["圆点", ...picks.map(({ ...props }, at) => "mixed" in props ? "" : <CheckInput key={at} type="radio" aria-label="圆点" {...props} />)],
        ["开关", ...picks.map((props, at) => "mixed" in props ? "" : <SwitchMark key={at} checked={"defaultChecked" in props}><input type="checkbox" role="switch" aria-label="开关" checked={"defaultChecked" in props} disabled={"disabled" in props} readOnly /></SwitchMark>)],
      ]} />
      <Table title="同一档一样高" columns={sizes.map((name) => ({ name }))} rows={[
        ["按钮", ...sizes.map((size) => <Button key={size} size={size} icon="folder" end="chevronDown">项目</Button>)],
        ["只有图标", ...sizes.map((size) => <IconButton key={size} size={size} variant="outline" icon="settings" label="设置" />)],
        ["复制", ...sizes.map((size) => <CopyButton key={size} size={size} variant="outline" value="文字" />)],
        ["输入框", ...sizes.map((size) => <Input key={size} size={size} className="du-overview-field" aria-label="输入框" placeholder="写点什么" />)],
        ["挑一个", ...sizes.map((size) => <NativeSelect key={size} size={size} className="du-overview-field" aria-label="挑一个" options={[{ value: "a", label: "上海" }]} />)],
        ["几段选一", ...sizes.map((size) => <Segments key={size} size={size} label="几段选一" value="a" onChange={nothing} options={[{ value: "a", label: "列表" }, { value: "b", label: "网格" }]} />)],
        ["一小枚", ...sizes.map((size) => <Chip key={size} size={size} icon="folder">项目</Chip>)],
      ]} />
      <Lines title="小牌子和记号" rows={[
        ["软底", tones.map((tone) => <Badge key={tone} tone={tone}>{tone}</Badge>)],
        ["描边", tones.map((tone) => <Badge key={tone} tone={tone} variant="outline">{tone}</Badge>)],
        ["实心", tones.map((tone) => <Badge key={tone} tone={tone} variant="solid">{tone}</Badge>)],
        ["小的，带图标或点", tones.map((tone, at) => <Badge key={tone} tone={tone} size="sm" {...(at % 2 ? { icon: "sparkle" as const } : { dot: true })}>{tone}</Badge>)],
        ["标签", <>{[1, 2, 3, 4, 5, 6, 7, 8].map((hue) => <Tag key={hue} hue={hue}>标签 {hue}</Tag>)}<Tag>没有颜色</Tag><Tag selected onPress={nothing}>选中</Tag><Tag onRemove={nothing}>能去掉</Tag><Tag disabled>停用</Tag></>],
        ["个数", <>{tones.map((tone) => <Counter key={tone} value={8} tone={tone} />)}<Counter value={128} strong tone="accent" /><Counter value={3} strong tone="danger" /></>],
        ["一个点", tones.map((tone) => <StatusDot key={tone} tone={tone} label={tone} live={tone === "accent"} />)],
        ["一件活的状态", states.map((state) => <StateMark key={state} state={state} />)],
        ["增减几行", <><ChangeCount added={48} removed={12} /><ChangeCount added={3} removed={0} /><ChangeCount added={0} removed={7} /><ChangeCount added={48} removed={12} bar /></>],
        ["按键", <><Shortcut keys="mod+k" /><Shortcut keys="mod+shift+p" /><Shortcut keys="alt+up" plain /></>],
      ]} />
      <Lines title="头像" rows={[
        ["人", (["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Avatar key={size} name="苏眠" kind="person" size={size} />)],
        ["智能体", (["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Avatar key={size} name="整理助手" kind="agent" icon="agent" size={size} />)],
        ["小组", (["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Avatar key={size} name="北窗" kind="team" size={size} />)],
        ["自己、在线、忙", <><Avatar name="林未" kind="person" hue="ink" /><Avatar name="苏眠" presence="online" /><Avatar name="周然" presence="busy" /><Avatar name="许青" presence="away" /><Avatar name="陈默" presence="offline" /><Avatar name="校对" kind="agent" icon="agent" busy /></>],
        ["一群", <AvatarGroup label="参与者" max={3}>{["苏眠", "周然", "许青", "陈默", "林一"].map((name) => <Avatar key={name} name={name} size="sm" />)}</AvatarGroup>],
      ]} />
      <Lines title="图标" rows={[
        ["五档大小", (["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Icon key={size} name="folder" size={size} />)],
        ["常用的", icons.map((name) => <Icon key={name} name={name} size="lg" />)],
      ]} />
      <Lines title="文字" rows={[
        ["标题", ([1, 2, 3, 4, 5] as const).map((level) => <Heading key={level} level={level}>第 {level} 级</Heading>)],
        ["九档大小", (["2xs", "xs", "sm", "md", "lg", "xl", "2xl", "3xl", "4xl"] as const).map((size) => <Text key={size} size={size}>字 Aa</Text>)],
        ["轻重", (["normal", "medium", "strong"] as const).map((weight) => <Text key={weight} weight={weight}>把春季计划写完</Text>)],
        ["颜色", (["ink", "subtle", "faint", "accent", "success", "warning", "danger", "info"] as const).map((tone) => <Text key={tone} tone={tone}>{tone}</Text>)],
        ["代码、链接", <><InlineCode>npm test</InlineCode><Text mono>src/index.ts</Text><Link href="#atoms">去看看</Link><Link href="#atoms" external>在外面打开</Link></>],
      ]} />
      <Lines title="进度和等待" rows={[
        ["转圈", (["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Spinner key={size} size={size} />)],
        ["做到哪了", <>{tones.map((tone, at) => <span key={tone} className="du-overview-field"><ProgressBar label={tone} tone={tone} value={20 + at * 14} /></span>)}<span className="du-overview-field"><ProgressBar label="说不准" /></span></>],
        ["一圈", tones.map((tone, at) => <ProgressRing key={tone} label={tone} tone={tone} value={20 + at * 14} />)],
        ["用了多少", tones.map((tone, at) => <span key={tone} className="du-overview-field"><MeterTrack label={tone} tone={tone} share={0.2 + at * 0.14} /></span>)],
        ["还没到", <><Skeleton width={148} /><Skeleton shape="block" width={148} height={32} /><Skeleton shape="circle" width={32} height={32} /><TypingDots label="正在写" /></>],
      ]} />
      <Lines title="版面" rows={[
        ["几种面", (["flat", "outlined", "raised", "sunken"] as const).map((level) => <Surface key={level} level={level}>{level}</Surface>)],
        ["排成一行，推到另一头", <Surface style={{ width: 420 }}><Row><Text>左边</Text><Spacer /><Button size="sm">右边</Button></Row></Surface>],
        ["正中间、固定比例", <><Surface pad={0} style={{ width: 160, height: 90 }}><Center style={{ height: "100%" }}><Text tone="subtle">正中间</Text></Center></Surface><Aspect ratio={16 / 9} style={{ width: 160, background: "var(--du-muted)" }} /></>],
        ["居中的一栏", <Surface level="sunken" style={{ width: "100%" }}><Container width={420}><Text>两侧留白随窗口宽窄变。</Text></Container></Surface>],
        ["分隔", <Stack style={{ width: 420 }}><Divider /><Divider label="今天" /></Stack>],
        ["跳过导航", <SkipLink href="#atoms">跳到正文</SkipLink>],
        ["日夜", <ThemeProvider value={{ mode: "light" }}><ThemeSwitch labels />{(["light", "dark"] as const).map((theme) => <ThemeScope key={theme} theme={theme} style={{ padding: "var(--du-space-3)", borderRadius: "var(--du-radius)" }}><Button variant="solid">{theme}</Button></ThemeScope>)}</ThemeProvider>],
      ]} />
    </div>
  ),
};
