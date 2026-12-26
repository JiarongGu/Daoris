import { useState } from "react";
import { Switch, TextArea } from "../../forms/index.ts";
import { Avatar } from "../../foundation/Avatar.tsx";
import { Button } from "../../foundation/Button.tsx";
import { SettingsChoice, SettingsConfirm, SettingsDraft, SettingsEntry, SettingsOrigins, SettingsPart, SettingsRow, SettingsRows, SettingsShell, SettingsValue } from "../index.ts";

const pages = [
  { id: "people", title: "协作者", icon: "people" as const, description: "谁能帮忙，各管什么。" }, { id: "rules", title: "许可", icon: "shieldCheck" as const, description: "哪些事先问你。", waiting: 1, waitingLabel: "1 项等你决定" },
];

/** 设置的一整页：左边选哪一页，右边一段段写下去。 */
export function SettingsPageExample() {
  const [page, setPage] = useState("people"), [open, setOpen] = useState(true), [writing, setWriting] = useState(false), [text, setText] = useState("句子短一点，不用英文缩写。引用资料时写明出处。"), [draft, setDraft] = useState(text), [ask, setAsk] = useState("ask"), [here, setHere] = useState(true);
  return (
    <SettingsShell title="设置" back={{ label: "回到对话", onBack: () => {} }} pages={pages} page={page} onPageChange={setPage}>
      {page === "people" ? (
        <SettingsPart title="一起做事的" description="每一位各有一张，写清它管什么。" actions={<Button size="sm" icon="plus">添一位</Button>}>
          <SettingsRows>
          <SettingsEntry title="墨言" mark={<Avatar name="墨言" kind="agent" decorative />} summary="主笔" actions={<Switch size="sm" aria-label="启用墨言" checked={here} onChange={setHere} />} open={open} onOpenChange={setOpen}>
              <SettingsRow title="给它的话" control={!writing && <Button size="sm" variant="ghost" onClick={() => { setDraft(text); setWriting(true); }}>改</Button>}>
                {writing
                  ? <SettingsDraft dirty={draft !== text} blocked={draft.trim() ? undefined : "写点什么才能保存"} onDiscard={() => setWriting(false)} onSave={() => { setText(draft); setWriting(false); }}><TextArea aria-label="给它的话" value={draft} onChange={setDraft} /></SettingsDraft>
                  : <SettingsValue lines={3}>{text}</SettingsValue>}
              </SettingsRow>
              <SettingsRow title="用哪个模型" description="没有单独指定，跟着项目走。"><SettingsOrigins label="这个值写在哪里" items={[{ relation: "生效中", origin: "项目", value: "远山 大" }, { relation: "被盖过", origin: "个人", value: "远山 中" }]} /></SettingsRow>
              <SettingsRow title="请它离开" description="做过的都还在。" control={<SettingsConfirm label="请墨言离开这个项目" words="正在做的会先停下。" confirm="请它离开" cancel="留下" onConfirm={() => {}}>移除</SettingsConfirm>} />
          </SettingsEntry>
          </SettingsRows>
        </SettingsPart>
      ) : (
        <SettingsPart title="先问我吗">
          <SettingsRows>
            <SettingsRow title="改文件" control={<SettingsChoice label="改文件" value={ask} onChange={setAsk} options={[{ value: "allow", label: "直接做", tone: "success" }, { value: "ask", label: "先问", tone: "warning" }, { value: "deny", label: "不许", tone: "danger" }]} />} />
            <SettingsRow title="联网" locked="由工作室统一规定" control={<SettingsChoice label="联网" value="deny" locked="由工作室统一规定" onChange={() => {}} options={[{ value: "allow", label: "直接做" }, { value: "deny", label: "不许" }]} />} />
          </SettingsRows>
        </SettingsPart>
      )}
    </SettingsShell>
  );
}
