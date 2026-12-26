import { useState } from "react";
import { IconButton } from "../../foundation/button.tsx";
import { StateMark } from "../../foundation/status.tsx";
import { ActorMark } from "../parts/basics.tsx";
import { type RailArrangement, RailSlot } from "../rail/arrange.tsx";
import { ContextRail, RailFacts, RailRow, RailRows, RailSection, type RailFolds } from "../rail/rail.tsx";
import { builder, checker, writer } from "./data.ts";
import { Piece, useStand } from "./kit.tsx";

const files = [["第二章.docx", "页面", "2 分钟"], ["目录.docx", "页面", "9 分钟"], ["图注核对.xlsx", "校对", "20 分钟"], ["翠鸟.png", "插图", "昨天"], ["封底草图.png", "插图", "昨天"], ["印厂回信.pdf", "", "周一"]] as const;
const steps = [["读策划案和旧手册", "done"], ["定下六页各写什么", "done"], ["写“湿地的早晨”", "running"], ["核对学名", "queued"], ["排版并导出", "queued"]] as const;

// 有事才画出来的一组：自己决定出不出现，所以外面要包 `RailSlot`。
function Waiting({ asked, answer }: { asked: boolean; answer: () => void }) {
  return asked && (
    <RailSection id="waiting" title="等你" count="1" needed>
      <RailRows><RailRow icon="chat" label="校对想换第四页的图" detail="等你点头" tone="warning" onOpen={answer} /></RailRows>
    </RailSection>
  );
}

function ArrangeDemo() {
  const { say } = useStand();
  const [arrangement, arrange] = useState<RailArrangement>({ order: ["outputs", "progress", "place"], hidden: ["context", "waiting"] });
  const [asked, ask] = useState(true);
  return (
    <Piece name="ContextRail arrangement" note="拖标题，或在标题上按 Alt 加上下键；标题旁的菜单里也能移动和隐藏，底部恢复。“等你”本来藏着，因为有事才显出来，点开答复后就不见了">
      <div style={{ maxWidth: 300 }}>
        <ContextRail label="按习惯整理的概览" arrangement={arrangement} onArrangementChange={next => { arrange(next); say(`记住 ${next.order.join("、") || "默认顺序"}；隐藏 ${next.hidden.join("、") || "无"}`); }}>
          <RailSlot id="waiting"><Waiting asked={asked} answer={() => { ask(false); say("答复了校对"); }} /></RailSlot>
          <RailSection id="place" title="环境" summary="春季采风"><RailRows><RailRow icon="folder" label="春季采风" detail="D:/活动" onOpen={() => say("打开文件夹")} /></RailRows></RailSection>
          <RailSection id="progress" title="进度" count="2 / 3" summary="写集合通知"><RailRows>
            <RailRow mark={<StateMark state="done" iconOnly />} label="看过采风守则" />
            <RailRow mark={<StateMark state="done" iconOnly />} label="定下集合地点" />
            <RailRow mark={<StateMark state="running" iconOnly />} label="写集合通知" />
          </RailRows></RailSection>
          <RailSection id="outputs" title="产出" count="2" summary="集合通知.md"><RailRows>
            <RailRow icon="fileText" label="集合通知.md" figure="刚刚" onOpen={() => say("打开集合通知.md")} />
            <RailRow icon="image" label="路线图.png" figure="9 分钟" onOpen={() => say("打开路线图.png")} />
          </RailRows></RailSection>
          <RailSection id="context" title="上下文" summary="守则、记忆"><RailRows>
            <RailRow icon="book" label="采风守则" onOpen={() => say("看守则")} />
            <RailRow icon="bookmark" label="记忆" figure="4" onOpen={() => say("看记忆")} />
          </RailRows></RailSection>
        </ContextRail>
      </div>
    </Piece>
  );
}

export function RailDemo() {
  const { say, stage } = useStand();
  const [folded, fold] = useState<RailFolds>({ tools: true });
  const [asking, ask] = useState(false);
  const [whole, showWhole] = useState(false);
  const full = stage !== "empty";
  const environment = (
    <RailSection id="place" title="环境" summary="春季导览手册"
      actions={<IconButton size="xs" icon="info" label="环境详情" aria-expanded={whole} onClick={() => showWhole(!whole)} />}>
      <RailRows>
        <RailRow icon="folder" label="春季导览手册" detail="D:/展览" hint="D:/展览/春季导览手册" onOpen={() => say("打开文件夹")}
          actions={<IconButton size="xs" icon="copy" label="复制路径" onClick={() => say("复制路径")} />} />
        {full && <RailRow icon="branch" label="spring-guide" detail="交稿到这里" figure="+214 −36" onOpen={() => say("看改动")} />}
      </RailRows>
      {whole && <RailFacts facts={[
        { id: "path", label: "完整路径", value: "D:/展览/春季导览手册", action: <IconButton size="xs" icon="copy" label="复制完整路径" onClick={() => say("复制完整路径")} /> },
        { id: "way", label: "文件怎么改", value: "在副本里工作，检查通过后合到 spring-guide" },
      ]} />}
    </RailSection>
  );
  return (
    <>
      <Piece name="ContextRail" note="上下键走过每一行；按住 Alt 点标题一起收起。切到“空的”，没有资料的组就不出现">
        <div style={{ maxWidth: 300 }}>
          <ContextRail label="概览" closed={folded} onClosedChange={fold}>
            {environment}
            {full && <RailSection id="progress" title="进度" count="2 / 5" summary="写“湿地的早晨”">
              <RailRows ordered>{steps.map(([label, state]) => <RailRow key={label} mark={<StateMark state={state} iconOnly />} label={label} current={state === "running"} />)}</RailRows>
            </RailSection>}
            {full && <RailSection id="outputs" title="产出" count={files.length} actions={<IconButton size="xs" icon="expand" label="在旁边看全部产出" onClick={() => say("看全部产出")} />}>
              <RailRows most={3}>{files.map(([name, folder, at]) => <RailRow key={name} icon={name.endsWith("png") ? "image" : "fileText"} label={name} detail={folder} figure={at} onOpen={() => say(`打开 ${name}`)}
                actions={<IconButton size="xs" icon="download" label={`保存 ${name}`} onClick={() => say(`保存 ${name}`)} />} />)}</RailRows>
            </RailSection>}
            {full && <RailSection id="context" title="上下文" summary="已用 62%">
              <RailRows>
                <RailRow icon="layers" label="已用" figure="62%" hint="12.4 万 / 20 万词元" meter={{ share: 0.62, label: "上下文用量", text: "62%" }} onOpen={() => say("看上下文")} />
                <RailRow icon="book" label="项目指令" detail="春季导览手册" onOpen={() => say("看指令")} />
                <RailRow icon="bookmark" label="记忆" figure="9" onOpen={() => say("看记忆")} />
              </RailRows>
            </RailSection>}
            {full && <RailSection id="tools" title="工具" count="2" summary="读写文件、共享盘">
              <RailRows>
                <RailRow icon="tool" label="读写文件" figure="6 个动作" />
                <RailRow icon="plug" label="共享盘" detail="连不上" tone="danger" onOpen={() => say("重新连接共享盘")} />
              </RailRows>
            </RailSection>}
          </ContextRail>
        </div>
      </Piece>
      <ArrangeDemo />
      <Piece name="RailRows ordered" note="一件工作经过了谁的手。需要人的那一行说得最清楚，可以就地回答">
        <div style={{ maxWidth: 300 }}>
          <ContextRail label="协作">
            <RailSection id="team" title="经手" count="3">
              <RailRows ordered>
                <RailRow state="done" mark={<ActorMark actor={writer} size="xs" />} label="写稿" detail={writer.name} figure="38 分钟" onOpen={() => say("打开写稿的会话")} />
                <RailRow state="returned" mark={<ActorMark actor={checker} size="xs" />} label="复核" detail="请改两处" tone="warning" figure="6 分钟" note="学名写错一处；第四页没有问题可猜。" onOpen={() => say("打开复核的会话")} />
                <RailRow state="now" current mark={<ActorMark actor={builder} size="xs" />} label="排版" detail="等你选纸" tone="warning" figure="刚刚" onOpen={() => say("打开排版的会话")} acting={asking}
                  actions={<IconButton size="xs" icon="chat" label="就在这里回答" aria-expanded={asking} onClick={() => ask(!asking)} />}>
                  {asking && <div className="du-context-note">这里放宿主自己的输入框。收起这一组再展开，写到一半的字还在。</div>}
                </RailRow>
              </RailRows>
            </RailSection>
          </ContextRail>
        </div>
      </Piece>
    </>
  );
}
