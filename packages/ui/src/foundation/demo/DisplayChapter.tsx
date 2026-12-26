import { useState } from "react";
import {
  Avatar, AvatarGroup, Badge, Button, Card, Counter, Disclosure, DisclosureGroup, Divider, Duration, Facts, Grid, IconButton, Row, Stack, Stat, StateMark, StatusDot, Tag, Text, Timestamp,
  type Presence, type WorkState,
} from "../index.ts";
import { Chapter, Sample } from "./Parts.tsx";

const people = ["林知远", "苏眠", "Ada Lovelace", "陈默", "周南", "Grace Hopper", "许清"];
const work: WorkState[] = ["draft", "queued", "running", "waiting", "paused", "done", "failed", "cancelled"];
const presences: Presence[] = ["online", "busy", "away", "offline"];
const firstTags = [{ name: "设计", hue: 1 }, { name: "待确认", hue: 2 }, { name: "文档", hue: 5 }, { name: "一个特别特别长的标签名字会在这里省略", hue: 7 }];

export function DisplayChapter() {
  const [tags, setTags] = useState(firstTags);
  const [chosen, setChosen] = useState<string[]>(["设计"]);
  const [model, setModel] = useState("balanced");
  const [count, setCount] = useState(97);
  const [opened, setOpened] = useState(0);
  const [starred, setStarred] = useState(false);
  const [start] = useState(() => Date.now());
  return (
    <>
      <Chapter id="foundation-status" title="身份与状态" description="人是圆的，智能体和项目是方的。状态靠形状区分，颜色只是帮忙。">
        <Sample title="头像" note="没有图片时用名字里的字；图片坏了也会退回文字。">
          {people.slice(0, 4).map((name) => <Avatar key={name} name={name} size="lg" />)}
          <Avatar name="图片坏了" src="data:image/png;base64,broken" size="lg" /><Avatar name="代码助手" shape="square" icon="agent" size="lg" hue={4} /><Avatar name="整理助手" shape="square" icon="sparkle" size="lg" hue={1} busy />
        </Sample>
        <Sample title="大小与在线">{(["xs", "sm", "md", "lg", "xl"] as const).map((size, at) => <Avatar key={size} name="苏眠" size={size} presence={presences[at % 4]} />)}</Sample>
        <Sample title="一群人"><AvatarGroup label="参与者" size="md" max={4} hiddenNames={people.slice(4)}>{people.map((name) => <Avatar key={name} name={name} size="md" />)}</AvatarGroup></Sample>
        <Sample title="工作处境">{work.map((state) => <StateMark key={state} state={state} />)}</Sample>
        <Sample title="徽标"><Badge>默认</Badge><Badge tone="accent" icon="sparkle">新</Badge><Badge tone="success" dot>已连接</Badge><Badge tone="warning">等你决定</Badge><Badge tone="danger" variant="solid">已中断</Badge><Badge variant="outline">只读</Badge><Badge size="sm" tone="info">测试版</Badge></Sample>
        <Sample title="计数" note="零默认不显示，超过上限写成加号。">
          <Button size="sm" onClick={() => setCount(count + 1)}>加一</Button><Button size="sm" onClick={() => setCount(0)}>清零</Button>
          <Counter value={count} label={`${count} 条未读`} /><Counter value={count} strong tone="accent" /><Counter value={0} showZero /><StatusDot tone="success" live label="正在运行" /><StatusDot tone="neutral" label="未运行" />
        </Sample>
        <Sample title="标签" note="可以点选，也可以移除；焦点在标签上按 Delete 同样移除。">
          {tags.map(({ name, hue }) => (
            <span key={name} className="du-foundation-demo-tag"><Tag hue={hue} selected={chosen.includes(name)} onPress={() => setChosen(chosen.includes(name) ? chosen.filter((other) => other !== name) : [...chosen, name])} onRemove={() => setTags(tags.filter((tag) => tag.name !== name))}>{name}</Tag></span>
          ))}
          <Tag disabled>不可用</Tag>
          {tags.length < firstTags.length && <Button size="xs" variant="ghost" onClick={() => setTags(firstTags)}>恢复</Button>}
        </Sample>
      </Chapter>

      <Chapter id="foundation-display" title="卡片与信息" description="整张卡能点时，真正的按钮是标题；里面的操作仍然单独可点。">
        <Sample title="可以打开的卡" stack>
          <Grid min={230} gap={3}>
            <Card title="首页改版" description="把三处入口合成一处，去掉重复的说明。" icon="folder" onPress={() => setOpened(opened + 1)}
              actions={<IconButton size="sm" icon="star" label={starred ? "取消收藏" : "收藏"} pressed={starred} onClick={() => setStarred(!starred)} />} footer={<><StateMark state="running" /><Timestamp at={start - 26 * 60_000} /></>} />
            <Card title="旧资料整理" description="名字很长的说明也会好好换行，不会把右边的按钮挤出去。" icon="archive" disabled onPress={() => undefined} />
          </Grid>
          <Text size="sm" tone="subtle">打开了 {opened} 次，{starred ? "已收藏" : "未收藏"}</Text>
        </Sample>
        <Sample title="可以选择的卡" stack>
          <Grid min={180} gap={3}>{([["fast", "轻快", "日常问答，马上回复"], ["balanced", "均衡", "大多数工作用它"], ["deep", "深思", "难题，愿意多等一会儿"]] as const).map(([id, title, description]) => <Card key={id} size="sm" title={title} description={description} selected={model === id} onPress={() => setModel(id)} />)}</Grid>
        </Sample>
        <Sample title="名字与值" note="没有值写作一横；悬停一行出现复制。" stack>
          <Facts items={[{ term: "状态", value: <StateMark state="done" /> }, { term: "位置", value: "D:/项目/道衍/src/Daoris.UI/src/foundation/tokens.css", copy: true }, { term: "负责人", value: <Row gap={2}><Avatar name="林知远" size="xs" decorative />林知远</Row> }, { term: "备注", value: "" }, { term: "已用时间", value: <Duration since={start} /> }]} />
        </Sample>
        <Sample title="数字" stack><Grid min={140} gap={4}><Stat label="完成的任务" value="128" change="12%" trend="up" tone="success" description="与上周相比" /><Stat label="平均等待" value="3.2" unit="分钟" change="8%" trend="down" tone="success" /><Stat label="失败" value="4" change="2" trend="up" tone="danger" /></Grid></Sample>
        <Sample title="时间" note="相对时间自己会变，悬停看完整时间。">{[20_000, 5 * 60_000, 3 * 3_600_000, 26 * 3_600_000, 4 * 86_400_000, 40 * 86_400_000].map((ago) => <Text key={ago} size="sm"><Timestamp at={start - ago} /></Text>)}</Sample>
        <Sample title="展开与收起" note="上下方向键在标题之间走。收起的内容不会被 Tab 走到。" stack>
          <DisclosureGroup defaultValue={["where"]}>
            <Disclosure id="where" variant="boxed" title="内容放在哪里" icon="folder" end="3 项">都在这台电脑上，换电脑前先导出。</Disclosure>
            <Disclosure id="who" variant="boxed" title="谁能看到" icon="people" description="默认只有你自己"><Stack gap={2} align="start"><Text>可以把单独一段会话分享出去。</Text><Button size="sm">管理分享</Button></Stack></Disclosure>
            <Disclosure id="off" variant="boxed" title="团队设置" icon="lock" disabled>看不到</Disclosure>
          </DisclosureGroup>
          <Disclosure title="单独一条，没有边框">适合放在消息里，例如思考过程。</Disclosure>
          <Divider label="今天" gap={2} />
        </Sample>
      </Chapter>
    </>
  );
}
