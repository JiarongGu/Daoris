import type { RootProps } from "../../foundation/utils.ts";
import { Tag } from "../../foundation/Status.tsx";
import { useEffect, useState, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { hostOf } from "../core/format.ts";
import { Button, CopyButton, cx, Icon, IconButton, isComposing, type IconSource, Badge } from "../core/foundation.ts";
import { Byline } from "../core/Parts.tsx";
import type { Actor, When } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "../core/controls.css";
import { Segments } from "../../foundation/Segments.tsx";
import { Switch, RadioGroup, type Choice } from "../../forms/choice/Choice.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { NativeSelect, Input } from "../../foundation/Input.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import "./share.css";

/** private 只有自己   people 指定的人   team 同一团队   link 有链接的人   public 任何人都能找到 */
export type ShareAudience = "private" | "people" | "team" | "link" | "public";

export interface SharedPerson extends Actor {
  id: string;
  role: string;
  /** 还没接受邀请。 */
  pending?: boolean;
}

export interface ShareState {
  audience: ShareAudience;
  /** 已经发布时的地址。 */
  url?: string | undefined;
  /** latest 总是最新的一版；fixed 停在分享时的那一版。 */
  follow: "latest" | "fixed";
  /** 分享出去的是第几版。 */
  version?: number | undefined;
  publishedAt?: When | undefined;
  /** 别人可以拿去改成自己的。 */
  remix?: boolean | undefined;
  people?: readonly SharedPerson[] | undefined;
  /** 允许嵌入的网站。空数组是哪里都不许。 */
  embedDomains?: readonly string[] | undefined;
}

export interface ShareDialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  value: ShareState;
  /** 改了哪一项就报告哪一项。返回 Promise 时等它做完再显示成改好了。 */
  onChange: (change: Partial<ShareState>) => unknown;
  /** 有哪些范围可选，缺的不显示，给 disabledReason 的显示但不能选。 */
  audiences?: readonly (ShareAudience | { value: ShareAudience; label?: string; description?: string; disabledReason?: string })[] | undefined;
  /** 最新是第几版。比分享的新时，会提醒要不要更新。 */
  latest?: number | undefined;
  onUpdate?: (() => unknown) | undefined;
  onInvite?: ((who: string, role: string) => unknown) | undefined;
  onRole?: ((person: SharedPerson, role: string) => unknown) | undefined;
  onRemovePerson?: ((person: SharedPerson) => unknown) | undefined;
  roles?: readonly { value: string; label: string }[] | undefined;
  /** 给地址和尺寸，写出嵌入代码。 */
  embedCode?: ((url: string) => string) | undefined;
  onOpenLink?: ((url: string) => void) | undefined;
  /** 分享前要知道的事，例如“里面引用了 2 个内部文件”。 */
  warning?: ReactNode;
}

const audienceIcons: Record<ShareAudience, IconSource> = { private: "lock", people: "people", team: "inbox", link: "link", public: "globe" };

/** 分享：给谁看、看哪一版、能不能拿去改、能嵌到哪里。随时可以收回。 */
export function ShareDialog({ open, onClose, title, value, onChange, audiences = ["private", "people", "link"], latest, onUpdate, onInvite, onRole, onRemovePerson, roles, embedCode, onOpenLink, warning }: ShareDialogProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  const [pending, setPending] = useState<ShareAudience>();
  const [tab, setTab] = useState<"link" | "embed">("link");
  const roleOptions = roles ?? [{ value: "view", label: t.share.canView }, { value: "comment", label: t.share.canComment }, { value: "edit", label: t.share.canEdit }];
  const live = value.audience !== "private";
  const behind = live && value.follow === "fixed" && latest !== undefined && value.version !== undefined && value.version < latest;

  const change = async (next: Partial<ShareState>) => act.run(() => onChange(next));
  const setAudience = async (audience: string) => {
    setPending(audience as ShareAudience);
    await change({ audience: audience as ShareAudience });
    setPending(undefined);
  };
  const options: Choice[] = audiences.map((entry) => {
    const own = typeof entry === "string" ? { value: entry } : entry;
    return { icon: audienceIcons[own.value], label: t.share.audience[own.value], description: t.share.about[own.value], ...own };
  });

  return (
    <Dialog open={open} onOpenChange={onClose} title={t.share.title(title)} busy={act.busy} className="du-artifacts-share"
      footerStart={live && value.publishedAt !== undefined ? <>{t.share.since} <Timestamp at={value.publishedAt} /></> : undefined}
      footer={<Button variant={live ? "outline" : "ghost"} disabled={act.busy} onClick={onClose}>{t.common.done}</Button>}>
      <div className="du-artifacts-share-stack" aria-busy={act.busy}>
        {act.error && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.error}</Callout>}
        <RadioGroup layout="cards" size="sm" aria-label={t.share.who} value={pending ?? value.audience} options={options} disabled={act.busy} onChange={(audience) => void setAudience(audience)} />
        {warning && live && <Callout size="sm" tone="warning">{warning}</Callout>}
        {behind && (
          <Callout size="sm" tone="info" icon="history" actions={onUpdate && <Button size="xs" busy={act.busy} onClick={() => void act.run(onUpdate)}>{t.share.update(latest)}</Button>}>
            {t.share.behind(value.version ?? 0, latest)}
          </Callout>
        )}

        {live && value.url && (
          <section>
            {embedCode && <Segments size="sm" as="tabs" label={t.share.how} value={tab} onChange={setTab} options={[{ value: "link", label: t.share.link, icon: "link" }, { value: "embed", label: t.share.embed, icon: "code" }]} />}
            {tab === "link" || !embedCode ? (
              <div className="du-artifacts-share-link">
                <Input readOnly value={value.url} aria-label={t.share.link} onFocus={(event) => event.currentTarget.select()} />
                <CopyButton value={value.url} variant="solid" size="md">{t.share.copyLink}</CopyButton>
                {onOpenLink && <IconButton icon="external" label={t.share.open} variant="outline" onClick={() => onOpenLink(value.url ?? "")} />}
              </div>
            ) : (
              <>
                <div className="du-artifacts-share-code"><pre tabIndex={0}>{embedCode(value.url)}</pre><CopyButton value={embedCode(value.url)} /></div>
                {value.embedDomains && <DomainList domains={value.embedDomains} busy={act.busy} onChange={(embedDomains) => change({ embedDomains })} />}
              </>
            )}
          </section>
        )}

        {value.audience === "people" && (
          <section aria-label={t.share.people}>
            {onInvite && <InviteRow roles={roleOptions} onInvite={onInvite} />}
            <ul className="du-artifacts-share-people">
              {value.people?.map((person) => (
                <li key={person.id}>
                  <Byline actor={person} size="sm" />
                  {person.pending && <Badge size="sm">{t.share.pending}</Badge>}
                  {onRole ? <NativeSelect size="sm" bare label={t.share.roleOf(person.name)} value={person.role} options={roleOptions} onChange={(role) => void act.run(() => onRole(person, role))} /> : <span>{roleOptions.find((role) => role.value === person.role)?.label ?? person.role}</span>}
                  {onRemovePerson && <IconButton icon="close" label={t.share.removePerson(person.name)} size="xs" onClick={() => void act.run(() => onRemovePerson(person))} />}
                </li>
              ))}
              {!value.people?.length && <li className="du-artifacts-quiet">{t.share.noPeople}</li>}
            </ul>
          </section>
        )}

        {live && (
          <section className="du-artifacts-share-rows">
            <div>
              <span><b>{t.share.follow}</b><small>{value.follow === "latest" ? t.share.followLatest : t.share.followFixed(value.version ?? latest ?? 1)}</small></span>
              <Switch label={t.share.follow} checked={value.follow === "latest"} disabled={act.busy} onChange={(on) => void change({ follow: on ? "latest" : "fixed" })} />
            </div>
            {value.remix !== undefined && (
              <div>
                <span><b>{t.share.remix}</b><small>{t.share.remixAbout}</small></span>
                <Switch label={t.share.remix} checked={value.remix} disabled={act.busy} onChange={(remix) => void change({ remix })} />
              </div>
            )}
          </section>
        )}
      </div>
    </Dialog>
  );
}

function InviteRow({ roles, onInvite }: { roles: readonly { value: string; label: string }[]; onInvite: (who: string, role: string) => unknown }) {
  const t = useArtifactWords();
  const [who, setWho] = useState("");
  const [role, setRole] = useState(roles[0]?.value ?? "view");
  const act = useAct(onInvite);
  const send = async () => { if (who.trim() && await act.run(who.trim(), role)) setWho(""); };
  return (
    <div className="du-artifacts-share-invite">
      <Input value={who} aria-label={t.share.invitee} placeholder={t.share.invitee} aria-invalid={Boolean(act.error) || undefined} onChange={(next) => { setWho(next); act.clear(); }}
        onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); void send(); } }} />
      <NativeSelect label={t.share.role} value={role} options={roles} onChange={setRole} />
      <Button busy={act.busy} disabled={!who.trim()} onClick={() => void send()}>{t.share.invite}</Button>
      {act.error && <p role="alert">{act.error}</p>}
    </div>
  );
}

function DomainList({ domains, busy, onChange }: { domains: readonly string[]; busy: boolean; onChange: (domains: string[]) => Promise<boolean> }) {
  const t = useArtifactWords();
  const [text, setText] = useState("");
  const [wrong, setWrong] = useState(false);
  const add = async () => {
    const raw = text.trim().toLowerCase();
    if (!raw) return;
    const host = hostOf(raw.includes("://") ? raw : `https://${raw}`);
    if (!/^(?:\*\.)?[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)+(?::\d+)?$|^localhost(?::\d+)?$/iu.test(raw.includes("://") ? host : raw)) { setWrong(true); return; }
    if (await onChange([...new Set([...domains, raw.includes("://") ? host : raw])])) setText("");
  };
  return (
    <div className="du-artifacts-share-domains">
      <b>{t.share.domains}</b>
      <small>{domains.length === 0 ? t.share.noDomains : t.share.domainsAbout}</small>
      <div>
        {domains.map((domain) => <Tag key={domain} removeLabel={t.share.removeDomain(domain)} disabled={busy} onRemove={() => void onChange(domains.filter((item) => item !== domain))}>{domain}</Tag>)}
        <Input value={text} placeholder="example.com" aria-label={t.share.addDomain} aria-invalid={wrong || undefined} onChange={(next) => { setText(next); setWrong(false); }}
          onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); void add(); } }} />
        <Button size="sm" disabled={busy || !text.trim()} onClick={() => void add()}>{t.share.addDomain}</Button>
      </div>
      {wrong && <p role="alert">{t.share.wrongDomain}</p>}
    </div>
  );
}

export interface PublishedFrameProps extends RootProps<HTMLElement> {
  title: string;
  by?: Actor | undefined;
  at?: When | undefined;
  /** 做的人自己写的一句说明。 */
  about?: ReactNode;
  onRemix?: (() => unknown) | undefined;
  onReport?: (() => void) | undefined;
  onOpenHome?: (() => void) | undefined;
  /** 外面来的内容，提醒没有核实过。 */
  unverified?: boolean | undefined;
  children: ReactNode;
}

/** 别人打开分享链接时看到的外壳：谁做的、能不能拿去改、不对劲往哪里说。 */
export function PublishedFrame({ title, by, at, about, onRemix, onReport, onOpenHome, unverified = true, children, className, style, ref }: PublishedFrameProps) {
  const t = useArtifactWords();
  const remix = useAct(onRemix);
  const [noted, setNoted] = useState(false);
  useEffect(() => setNoted(false), [title]);
  return (
    <section style={style} ref={ref} aria-label={title} className={cx("du-artifacts-published", className)}>
      <header>
        {onOpenHome && <IconButton icon="home" label={t.published.home} size="sm" onClick={onOpenHome} />}
        <div><h2>{title}</h2><p>{by && <Byline actor={by} size="xs" />}{at !== undefined && <Timestamp at={at} />}{about && <span>{about}</span>}</p></div>
        {onReport && <Button size="sm" variant="ghost" icon="flag" onClick={onReport}>{t.published.report}</Button>}
        {onRemix && <Button size="sm" variant="solid" icon="edit" busy={remix.busy} hint={t.published.remixHint} onClick={() => void remix.run()}>{t.published.remix}</Button>}
      </header>
      {remix.error && <Callout size="sm" tone="danger" onDismiss={remix.clear}>{remix.error}</Callout>}
      {unverified && !noted && <Callout size="sm" icon={<Icon name="info" size="md" />} onDismiss={() => setNoted(true)}>{t.published.unverified}</Callout>}
      <div>{children}</div>
    </section>
  );
}
