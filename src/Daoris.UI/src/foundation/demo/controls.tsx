import { useRef, useState } from "react";
import {
  Button, ButtonGroup, ButtonLink, ConfirmButton, CopyButton, HoldButton, IconButton, InlineMessage, Pressable, Row, Text, ToggleButton,
  type ButtonSize, type PressInfo,
} from "../index.ts";
import { Chapter, Sample, wait } from "./parts.tsx";

const sizes: ButtonSize[] = ["xs", "sm", "md", "lg"];
const spoken = { mouse: "鼠标", touch: "触摸", pen: "笔", keyboard: "键盘", virtual: "读屏或脚本" } as const;

function Saving() {
  const turns = useRef(0);
  const [result, setResult] = useState<"saved" | "failed">();
  const save = async () => {
    setResult(undefined);
    await wait(1400);
    setResult(++turns.current % 2 ? "saved" : "failed");
  };
  return (
    <>
      <Button variant="solid" action={save} busyLabel="正在保存">保存</Button>
      <Button icon="refresh" action={() => wait(1200)}>重新读取</Button>
      <Button action={() => wait(1200)}>没有图标</Button>
      {result && <InlineMessage tone={result === "saved" ? "success" : "danger"}>{result === "saved" ? "已保存" : "没能保存，再按一次试试"}</InlineMessage>}
    </>
  );
}

export function ControlsChapter() {
  const [view, setView] = useState("list");
  const [pinned, setPinned] = useState(true);
  const [unread, setUnread] = useState(3);
  const [log, setLog] = useState("还没有按过");
  const [cleared, setCleared] = useState(0);
  const [removed, setRemoved] = useState(false);
  const report = (what: string, info: Pick<PressInfo, "source"> & Partial<PressInfo>) =>
    setLog(`${what} · 来自${spoken[info.source]}${info.mod ? " · 按着 Ctrl 或 Command" : ""}${info.shift ? " · 按着 Shift" : ""}`);
  return (
    <Chapter id="foundation-buttons" title="按钮" description="一屏只放一个实心按钮，其余用描边、软底或无底。">
      <Sample title="样式">
        <Button variant="solid" icon="plus">新建任务</Button><Button>打开项目</Button><Button variant="soft">稍后</Button><Button variant="ghost">取消</Button>
      </Sample>
      <Sample title="语气" note="实心默认是主色，加 neutral 是墨色。">
        <Button variant="solid" tone="neutral">墨色</Button><Button tone="accent" icon="sparkle">润色</Button><Button variant="soft" tone="accent">接受</Button>
        <Button variant="solid" tone="danger">删除</Button><Button tone="danger">拒绝</Button><Button variant="ghost" tone="danger" icon="trash">移除</Button>
      </Sample>
      <Sample title="尺寸">{sizes.map((size) => <Button key={size} size={size} icon="folder" trailing="chevronDown">项目</Button>)}</Sample>
      <Sample title="进行中" note="返回 Promise 就自动进入进行中：宽度、焦点不变，不接受第二次按。每隔一次会失败。"><Saving /></Sample>
      <Sample title="不能按" note="给出原因的仍可聚焦，悬停或用 Tab 走到时能看到为什么。">
        <Button disabled>不可用</Button><Button variant="solid" disabledReason="先选一个项目，才能开始">开始</Button><IconButton icon="microphone" label="语音输入" disabledReason="没有找到麦克风" />
      </Sample>
      <Sample title="只有图标" note="名字必填，悬停就是提示。快速移过几个时，后面的提示立即出现。">
        {sizes.map((size) => <IconButton key={size} size={size} icon="settings" label="设置" shortcut="mod+," />)}
        <IconButton icon="bell" label="通知" badge={unread} onClick={() => setUnread((count) => (count ? 0 : 128))} />
        <IconButton icon="chat" label="会话" badge />
        <IconButton icon="arrowUp" label="发送" variant="solid" round shortcut="enter" />
        <IconButton icon="stop" label="停止" variant="solid" tone="neutral" round />
        <IconButton icon="pin" label={pinned ? "取消置顶" : "置顶"} pressed={pinned} onClick={() => setPinned(!pinned)} />
      </Sample>
      <Sample title="成组">
        <ButtonGroup label="显示方式">{([["list", "列表"], ["grid", "网格"], ["table", "表格"]] as const).map(([id, name]) => <Button key={id} icon={id} aria-pressed={view === id} onClick={() => setView(id)}>{name}</Button>)}</ButtonGroup>
        <ButtonGroup label="合并" variant="solid"><Button>合并改动</Button><IconButton icon="chevronDown" label="其他合并方式" /></ButtonGroup>
        <ToggleButton icon="globe" defaultPressed>联网</ToggleButton>
      </Sample>
      <Sample title="复制"><CopyButton value="npm run build" /><CopyButton value={async () => { await wait(300); return new Date().toISOString(); }} variant="outline">复制现在的时间</CopyButton><CopyButton value={() => Promise.reject(new Error("示例"))} variant="outline">总是失败</CopyButton></Sample>
      <Sample title="防误触" note="可以挽回的按两次；不可挽回的按住。松手、移开、按 Esc 都算放弃。">
        <ConfirmButton icon="archive" confirmLabel="再按一次归档" onConfirm={async () => { await wait(900); setCleared((count) => count + 1); }}>归档会话</ConfirmButton>
        <HoldButton icon="trash" disabled={removed} onConfirm={() => setRemoved(true)}>{removed ? "已删除" : "按住删除"}</HoldButton>
        {removed && <Button variant="ghost" onClick={() => setRemoved(false)}>恢复示例</Button>}
        {cleared > 0 && <Text size="sm" tone="subtle">已归档 {cleared} 次</Text>}
      </Sample>
      <Sample title="链接与长文字">
        <ButtonLink href="https://react.dev" external>查看文档</ButtonLink>
        <span className="du-foundation-demo-narrow"><Button icon="file" block>一个名字特别长的文件，按钮不会被撑开</Button></span>
      </Sample>
      <Sample title="按压来源" note="整行、整格都用 Pressable。试试 Ctrl 加点击、回车、按住半秒。" stack>
        <Pressable className="du-foundation-demo-press" onPress={(info) => report("按下", info)} onLongPress={(info) => report("长按", info)}><Row justify="between"><Text weight="medium">在这里按</Text><Text size="sm" tone="subtle">{log}</Text></Row></Pressable>
      </Sample>
    </Chapter>
  );
}
