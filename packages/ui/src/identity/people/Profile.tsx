import { useRef, type ReactNode } from "react";
import type { LinkedMethod, LinkedMethodEvent, Profile, ProfileEvent, Report } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Handle, Item, ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { Avatar, Button, Icon, InlineEdit, Menu, Timestamp, renderIcon, useConfirm, type IconName, type MenuEntry } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/people.css";

export interface ProfileCardProps {
  profile: Profile;
  onEvent: Report<ProfileEvent>;
  /** 放在下面的内容，例如套餐。 */
  children?: ReactNode;
}

/** 自己的名片：名字、头像。换头像时把文件交给宿主，裁切与上传都不在这里做。 */
export function ProfileCard({ profile, onEvent, children }: ProfileCardProps) {
  const w = useAccessWords().profile, report = useReport(onEvent), file = useRef<HTMLInputElement>(null), { managed } = profile;
  const choose = () => file.current?.click();
  const picture = <button type="button" className="du-identity-picture" aria-label={w.changePicture} aria-busy={report.busy("picture") || undefined} disabled={!!managed} onClick={profile.picture ? undefined : choose}>
    <Avatar name={profile.name} src={profile.picture} size="xl" decorative />{!managed && <span><Icon name="edit" size="sm" /></span>}
  </button>;
  return (
    <Panel aria-label={w.title}>
      <div className="du-identity-hero">
        {profile.picture && !managed ? <Menu label={w.changePicture} trigger={picture} entries={[
          { id: "choose", label: w.choosePicture, icon: <Icon name="image" />, onSelect: choose },
          { id: "clear", label: w.clearPicture, icon: <Icon name="trash" />, onSelect: () => report.send({ type: "picture", file: null }, "picture") },
        ]} /> : picture}
        <input ref={file} type="file" accept="image/*" hidden onChange={(event) => {
          const picked = event.target.files?.[0];
          event.target.value = "";
          if (picked) report.send({ type: "picture", file: picked }, "picture");
        }} />
        <div>
          <strong className="du-identity-profile-name">{managed ? profile.name : <InlineEdit value={profile.name} label={w.name} check={(next: string) => (next ? undefined : w.needName)} onCommit={(name: string) => report.send({ type: "rename", name }, "name")} />}</strong>
          <span className="du-identity-item-detail">{profile.handle && <Handle>{profile.handle}</Handle>}{profile.joinedAt !== undefined && <span>{w.joined} <Timestamp at={profile.joinedAt} format="date" hint={false} /></span>}{managed && <ManagedMark managed={managed} />}</span>
        </div>
      </div>
      <Trouble of={report} at="name" /><Trouble of={report} at="picture" />
      {children}
    </Panel>
  );
}

export interface LinkedMethodsProps {
  methods: readonly LinkedMethod[];
  /** 还能添上哪些，例如通行密钥。 */
  options?: readonly { id: string; title: string; description?: string; icon?: IconName; unavailable?: string }[];
  onEvent: Report<LinkedMethodEvent>;
}

/** 能用哪些办法登录自己这个身份。最后一种移不掉，否则就再也进不来了。 */
export function LinkedMethods({ methods, options = [], onEvent }: LinkedMethodsProps) {
  const w = useAccessWords().profile, report = useReport(onEvent), [ask, question] = useConfirm();
  const entries: MenuEntry[] = options.map((one) => ({ id: one.id, label: one.title, description: one.unavailable ?? one.description, icon: <Icon name={one.icon ?? "key"} />, disabled: !!one.unavailable, onSelect: () => report.send({ type: "link", option: one.id }, "link") }));
  return (
    <Panel title={w.methods} description={w.methodsDetail} actions={entries.length > 0 && <Menu label={w.addMethod} align="end" entries={entries} trigger={<Button size="sm" icon="plus" busy={report.busy("link")}>{w.addMethod}</Button>} />}>
      <Trouble of={report} at="link" />
      <ul className="du-identity-list">
        {methods.map((one) => (
          <Item key={one.id} mark={<span className="du-identity-glyph">{renderIcon(one.icon ?? "key", "md")}</span>} title={<span>{one.title}</span>} tags={one.managed && <ManagedMark managed={one.managed} />}
            description={[one.handle && <Handle>{one.handle}</Handle>, one.description, one.usedAt !== undefined ? <>{w.used} <Timestamp at={one.usedAt} /></> : one.addedAt !== undefined && <>{w.added} <Timestamp at={one.addedAt} format="date" /></>]}
            below={<Trouble of={report} at={one.id} />}
            side={!one.managed && <Button size="sm" variant="ghost" busy={report.busy(one.id)} disabledReason={methods.length < 2 ? w.lastMethod : undefined}
              onClick={() => void ask({ title: w.removeMethodAsk(one.title), description: w.removeMethodDetail, confirmLabel: w.removeMethod, tone: "danger", onConfirm: () => report.send({ type: "unlink", method: one.id }, one.id) })}>{w.removeMethod}</Button>} />
        ))}
      </ul>
      {question}
    </Panel>
  );
}

export interface GraveAct {
  id: string;
  title: string;
  description?: string;
  /** 按钮上的字。 */
  label: string;
  /** 再问一次时的话。不写就用 title 与 detail。 */
  ask?: { title: string; description?: string };
  /** 要照着打一遍的字，只给收不回来的事。 */
  word?: string;
  /** 现在不能做的原因。 */
  blocked?: string;
  tone?: "danger" | "neutral";
}

export interface DangerZoneProps {
  title?: string;
  items: readonly GraveAct[];
  onEvent: Report<{ type: string }>;
}

/** 退出所有设备、删除账户这类重的事放在一处，都要再问一次。做什么由宿主列。 */
export function DangerZone({ title, items, onEvent }: DangerZoneProps) {
  const w = useAccessWords().profile, report = useReport(onEvent), [ask, question] = useConfirm();
  return (
    <Panel title={title ?? w.danger}>
      <ul className="du-identity-list">
        {items.map((one) => (
          <Item key={one.id} title={<span>{one.title}</span>} description={[one.description]} below={<Trouble of={report} at={one.id} />}
            side={<Button size="sm" tone={one.tone === "neutral" ? "neutral" : "danger"} busy={report.busy(one.id)} disabledReason={one.blocked}
              onClick={() => void ask({ title: one.ask?.title ?? one.title, description: one.ask?.description ?? one.description, confirmLabel: one.label, word: one.word, tone: one.tone === "neutral" ? "accent" : "danger", onConfirm: () => report.send({ type: one.id }, one.id) })}>{one.label}</Button>} />
        ))}
      </ul>
      {question}
    </Panel>
  );
}
