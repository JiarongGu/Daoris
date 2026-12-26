import { useDeferredValue, useMemo, useState } from "react";
import {
  announce, Clamp, Empty, Grid, Heading, Hint, Highlight, Icon, iconNames, InlineCode, Kbd, Link, Pressable, Row, ScrollArea, Shortcut, Stack, Surface, Text, Truncate, useCopy,
  type IconName, type TextScale,
} from "../index.ts";
import { Chapter, Sample } from "./parts.tsx";

const faces: [name: string, use: string][] = [
  ["bg", "页面底色"], ["surface", "卡片、输入框"], ["raised", "浮层"], ["muted", "次要填充"], ["sunken", "凹下的区域"],
];
const inks: [string, string][] = [["ink", "正文"], ["subtle", "次要文字"], ["faint", "可以不看的"], ["line", "细线"], ["line-strong", "控件描边"]];
const tones: [string, string][] = [["accent", "主要动作"], ["success", "完成"], ["warning", "等你决定"], ["danger", "失败"], ["info", "说明"]];

function Swatch({ name, use }: { name: string; use: string }) {
  const { state, copy } = useCopy();
  return (
    <Pressable className="du-foundation-demo-swatch" onPress={() => { void copy(`var(--du-${name})`).then((done) => announce(done ? "变量名已复制" : "没能复制")); }}>
      <span className="du-foundation-demo-chip" style={{ backgroundColor: `var(--du-${name})` }}>{state === "copied" && <Icon name="check" size="lg" />}</span>
      <Text size="sm" weight="medium">{use}</Text>
      <Text size="xs" tone="subtle" mono>--du-{name}</Text>
    </Pressable>
  );
}

const scale: [TextScale, string][] = [["4xl", "欢迎回来"], ["3xl", "今天想做什么"], ["2xl", "页面标题"], ["xl", "分段标题"], ["lg", "强调的一句话"], ["md", "正文。界面里的大多数文字都是这一号。"], ["sm", "说明与次要信息"], ["xs", "时间、数量、辅助标注"]];

function IconBoard() {
  const [query, setQuery] = useState("");
  const wanted = useDeferredValue(query.trim().toLowerCase());
  const found = useMemo(() => iconNames.filter((name) => name.toLowerCase().includes(wanted)), [wanted]);
  const [last, setLast] = useState<IconName>();
  const { copy } = useCopy();
  return (
    <Stack gap={3}>
      <Row gap={3} wrap>
        <label className="du-foundation-demo-search"><Icon name="search" /><input type="search" value={query} placeholder="用英文名找图标" aria-label="找图标" onChange={(event) => setQuery(event.target.value)} /></label>
        <Text size="sm" tone="subtle" tabular>{found.length} / {iconNames.length}</Text>
        {last && <Text size="sm" tone="subtle">已复制 <InlineCode>{last}</InlineCode></Text>}
      </Row>
      {found.length === 0
        ? <Empty layout="panel" art="search" title={`没有叫“${query}”的图标`} description="名字说的是画的是什么，例如 folder、branch、sparkle。" />
        : (
          <ScrollArea label="全部图标" maxHeight={300}>
            <div className="du-foundation-demo-icons">
              {found.map((name) => (
                <Hint key={name} content={name}>
                  <Pressable aria-label={name} onPress={() => { void copy(name).then((done) => { if (done) setLast(name); }); }}><Icon name={name} size="lg" /></Pressable>
                </Hint>
              ))}
            </div>
          </ScrollArea>
        )}
    </Stack>
  );
}

const story = "这次整理把三个月里散在各处的记录收到了一起。先按项目分开，再按时间排好；重复的只留最新一份，旧的放进归档，没有删除任何东西。中间遇到两处说法不一致，已经在原文旁边标出来，等你看过再定。整理完之后，每个项目都有一页概要，写着现在到哪一步、下一步是什么、卡在哪里。";

export function DesignChapter() {
  const [width, setWidth] = useState(320);
  const [query, setQuery] = useState("主题 设计");
  return (
    <>
      <Chapter id="foundation-color" title="颜色" description="中性灰区分层级，蓝色突出主要操作。点一格复制变量名。">
        <Sample title="面与墨" note="面分五层，字分三级。" stack>
          <Grid min={128} gap={2}>{faces.map(([name, use]) => <Swatch key={name} name={name} use={use} />)}</Grid>
          <Grid min={128} gap={2}>{inks.map(([name, use]) => <Swatch key={name} name={name} use={use} />)}</Grid>
        </Sample>
        <Sample title="语义色" note="每种都有本色、软底、软底上的字三个值。" stack>
          <Grid min={128} gap={2}>{tones.map(([name, use]) => <Swatch key={name} name={name} use={use} />)}</Grid>
          <Row gap={2} wrap>{tones.map(([name, use]) => <span key={name} className="du-foundation-demo-soft" style={{ backgroundColor: `var(--du-${name}-soft)`, color: `var(--du-${name}-ink)` }}>{use}</span>)}</Row>
        </Sample>
        <Sample title="分类色" note="只用来区分，不表达好坏。">
          {Array.from({ length: 8 }, (_, at) => <span key={at} className="du-foundation-demo-hue" style={{ backgroundColor: `var(--du-hue-${at + 1}-soft)`, color: `var(--du-hue-${at + 1})` }}>{at + 1}</span>)}
        </Sample>
        <Sample title="层次" note="细线、阴影、凹下，一处只用一种。">
          {(["outlined", "raised", "sunken"] as const).map((level) => <Surface key={level} level={level} className="du-foundation-demo-level">{{ outlined: "细线", raised: "浮起", sunken: "凹下" }[level]}</Surface>)}
        </Sample>
      </Chapter>

      <Chapter id="foundation-text" title="文字" description="中文优先的字号、行高与字体。大标题可以用衬线。">
        <Sample title="字号" note="整套跟着外观里的字号一起变。" stack>
          {scale.map(([size, words]) => <div key={size} className="du-foundation-demo-type"><Text size="xs" tone="faint" mono>{size}</Text><Text size={size}>{words}</Text></div>)}
        </Sample>
        <Sample title="衬线标题" stack><Heading level={3} size="3xl" display>把想法交给它，剩下的慢慢来</Heading></Sample>
        <Sample title="行内元素" stack>
          <Text as="p">改动在 <InlineCode>src/theme.tsx</InlineCode> 里，按 <Shortcut keys="mod+shift+k" /> 打开命令，或者先看<Link href="#foundation-color">颜色说明</Link>和<Link href="https://react.dev" external>外部文档</Link>。单独一枚按键写作 <Kbd>F2</Kbd>。</Text>
        </Sample>
        <Sample title="放不下时" note="拖动滑杆改变宽度。真的省略了，悬停才给全文；路径从中间省略，保住文件名。" stack>
          <input type="range" min={120} max={560} value={width} aria-label="容器宽度" onChange={(event) => setWidth(Number(event.target.value))} />
          <Surface level="sunken" pad={3} style={{ width, maxWidth: "100%" }}>
            <Truncate>一个相当长的会话标题，写着这周要完成的所有事情</Truncate>
            <Truncate at="middle">D:/项目/道衍/src/Daoris.UI/src/foundation/tokens.css</Truncate>
          </Surface>
        </Sample>
        <Sample title="长文收起" note="没有超出就不会出现展开按钮。" stack><Clamp lines={2}>{story}</Clamp><Clamp lines={2}>只有一句话。</Clamp></Sample>
        <Sample title="标出命中" note="空格隔开的每个词都会标。特殊符号按原样找。" stack>
          <label className="du-foundation-demo-search"><Icon name="search" /><input value={query} aria-label="要标出的词" onChange={(event) => setQuery(event.target.value)} /></label>
          <Text as="p"><Highlight query={query}>主题设计稿（v2.0）已经更新，主题变量和设计说明放在一起。</Highlight></Text>
        </Sample>
      </Chapter>

      <Chapter id="foundation-icons" title="图标" description="统一描边，小图标自动略粗，大图标略细。点一下复制名字。">
        <IconBoard />
        <Sample title="大小">{(["xs", "sm", "md", "lg", "xl"] as const).map((size) => <Icon key={size} name="folder" size={size} />)}</Sample>
      </Chapter>
    </>
  );
}
