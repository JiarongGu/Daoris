import { useEffect, useState } from "react";
import {
  Banner, Button, Callout, Empty, ErrorState, Grid, InlineMessage, Loading, Pending, ProgressBar, ProgressRing, Row, Shimmer, Skeleton, SkeletonText, Spinner, Stack, Surface, Text, TypingDots, useToast,
} from "../index.ts";
import { Chapter, Sample, wait } from "./Parts.tsx";

function Notices() {
  const toast = useToast();
  const [items, setItems] = useState(3);
  return (
    <>
      <Button onClick={() => toast.show({ title: "已保存", tone: "success" })}>一句话</Button>
      <Button disabled={items === 0} onClick={() => { setItems(items - 1); toast.show({ title: "已归档一段会话", action: { label: "撤销", onPress: () => setItems((count) => count + 1) } }); }}>可以撤销（{items}）</Button>
      <Button onClick={() => { void toast.track(wait(2200), { loading: "正在导出", done: () => ({ title: "导出完成", description: "放在下载文件夹里" }), failed: "没能导出" }); }}>跟着进度</Button>
      <Button onClick={() => { toast.track(wait(1600).then(() => { throw new Error("连接被重置"); }), { loading: "正在连接", done: "已连接", failed: (reason) => ({ title: "没能连接", description: reason instanceof Error ? reason.message : "原因不明" }) }).catch(() => undefined); }}>会失败的</Button>
      <Button variant="ghost" onClick={() => { for (let at = 1; at <= 6; at++) toast.show(`第 ${at} 条通知`); }}>一次六条</Button>
      <Button variant="ghost" onClick={() => toast.clear()}>全部收起</Button>
    </>
  );
}

function Progress() {
  const [value, setValue] = useState(35);
  const [running, setRunning] = useState(false);
  useEffect(() => {
    if (!running) return;
    const timer = setInterval(() => setValue((now) => Math.min(100, now + 4)), 220);
    return () => clearInterval(timer);
  }, [running]);
  const done = value >= 100;
  return (
    <Stack gap={4}>
      <Row wrap><Button size="sm" onClick={() => { if (done) setValue(0); setRunning(!running || done); }}>{running && !done ? "暂停" : done ? "重来" : "开始"}</Button><Button size="sm" variant="ghost" onClick={() => { setRunning(false); setValue(0); }}>归零</Button></Row>
      <ProgressBar label="整理文件" showLabel value={value} valueText={`${Math.round(value * 0.24)} / 24 个文件`} tone={done ? "success" : "accent"} />
      <ProgressBar label="正在连接" size="sm" />
      <Row gap={5}><ProgressRing label="整理文件" value={value} tone={done ? "success" : "accent"} /><ProgressRing label="整理文件" value={value} size={56} center tone={done ? "success" : "accent"} /><ProgressRing label="正在连接" size={32} /></Row>
    </Stack>
  );
}

function Reloading() {
  const [busy, setBusy] = useState(false);
  const [first, setFirst] = useState(false);
  const load = async (fresh: boolean, ms: number) => { setFirst(fresh); setBusy(true); await wait(ms); setBusy(false); };
  return (
    <Stack gap={3}>
      <Row wrap><Button size="sm" disabled={busy} onClick={() => { void load(true, 1800); }}>第一次加载</Button><Button size="sm" disabled={busy} onClick={() => { void load(false, 1500); }}>刷新旧内容</Button><Button size="sm" disabled={busy} onClick={() => { void load(false, 90); }}>很快就好</Button></Row>
      <Surface>
        <Pending busy={busy} {...(first ? { placeholder: <Row gap={3} align="start"><Skeleton shape="circle" width={36} /><SkeletonText lines={3} /></Row> } : {})}>
          <Text as="p">三件事已经完成，还有一件在等你决定。最近的改动都在今天上午，没有发现互相冲突的地方。</Text>
        </Pending>
      </Surface>
    </Stack>
  );
}

export function FeedbackChapter() {
  const [shown, setShown] = useState(true);
  const [online, setOnline] = useState(false);
  const [recovered, setRecovered] = useState(0);
  return (
    <>
      <Chapter id="foundation-feedback" title="反馈" description="先说发生了什么，再给能做的事。原文收起来，需要时再看。">
        <Sample title="通知" note="鼠标停上去或焦点进去就不再计时，窗口不在眼前也不计。最多露出三条，其余排队。"><Notices /></Sample>
        <Sample title="内容里的提醒" stack>
          {shown ? <Callout tone="warning" title="这个文件夹里有没保存的改动" onDismiss={() => setShown(false)} actions={<><Button size="sm" variant="solid">先保存</Button><Button size="sm" variant="ghost">继续</Button></>}>切换之后它们会留在原处，但不会带过去。</Callout> : <Button size="sm" variant="ghost" onClick={() => setShown(true)}>再显示一次</Button>}
          <Callout tone="danger" title="没能连接到服务" details={"Error: connect ECONNREFUSED 127.0.0.1:4310\n    at TCPConnectWrap.afterConnect"}>检查服务是否已经启动。</Callout>
          <Callout tone="success">全部检查都通过了。</Callout><Callout tone="info">深色与浅色各有一套阴影。</Callout><Callout>普通的补充说明。</Callout>
        </Sample>
        <Sample title="窗口顶上的一条" stack>
          {online ? <Banner tone="success" onDismiss={() => setOnline(false)}>已经重新连上，刚才写的内容都还在。</Banner> : <Banner tone="warning" actions={<Button size="xs" action={async () => { await wait(1200); setOnline(true); }}>重新连接</Button>}>网络断开了，内容先存在本机。</Banner>}
        </Sample>
        <Sample title="控件旁边的一句"><InlineMessage tone="success" live={false}>已保存</InlineMessage><InlineMessage tone="danger" live={false}>名字不能为空</InlineMessage><InlineMessage live={false}>只有你能看到</InlineMessage></Sample>
      </Chapter>

      <Chapter id="foundation-loading" title="加载" description="很快就好的事不闪一下；要等的事说清在等什么。">
        <Sample title="转动与等待"><Spinner size="sm" /><Spinner size="lg" /><Spinner size="xl" /><Loading layout="inline" label="正在读取文件夹" delay={0} /><Shimmer>正在思考</Shimmer><TypingDots label="对方正在输入" /></Sample>
        <Sample title="进度" stack><Progress /></Sample>
        <Sample title="内容到来之前" note="第一次用占位，之后只把旧内容压淡。九十毫秒的加载看不到任何变化。" stack><Reloading /></Sample>
      </Chapter>

      <Chapter id="foundation-empty" title="空与错" description="空白页说清现在的处境，给一个能走的下一步。">
        <Grid min={260} gap={3}>
          <Surface pad={0}><Empty art="chat" title="还没有会话" description="从一句话开始，也可以把文件拖进来。" actions={<Button variant="solid" icon="compose">开始会话</Button>} /></Surface>
          <Surface pad={0}><Empty art="done" title="都处理完了" description="有新的事需要你决定时，会出现在这里。" /></Surface>
          <Surface pad={0}><Empty art="folder" title="这个文件夹是空的" /></Surface>
          <Surface pad={0}><Empty art="plug" title="还没有连接任何服务" actions={<Button>添加连接</Button>} /></Surface>
        </Grid>
        <Surface pad={0}><ErrorState title={recovered ? `又试了 ${recovered} 次，还是没有成功` : "没能打开这段会话"} description="文件可能正被别的程序占用，关掉它再试。" detail={"IOException: The process cannot access the file\n'会话/2026-12.jsonl' because it is being used by another process."} onRetry={async () => { await wait(1300); setRecovered((count) => count + 1); }} /></Surface>
        <Surface pad={0}><Empty layout="line" title="没有符合条件的结果。" actions={<Button size="sm" variant="ghost">清除筛选</Button>} /></Surface>
        <Surface pad={0}><Empty layout="page" art="inbox" title="今天很清静" description="整页的空白用衬线大字。" /></Surface>
      </Chapter>
    </>
  );
}
