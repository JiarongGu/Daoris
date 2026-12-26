import type { RootProps } from "../../foundation/utils.ts";
import { CheckInput } from "../../foundation/Check.tsx";
import { useEffect, useId, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { clock, hostOf } from "../core/format.ts";
import { announce, Button, cx, Icon, IconButton, isComposing, renderIcon, useNow, type IconName, type IconSource } from "../core/foundation.ts";
import { Byline } from "../core/Parts.tsx";
import type { Actor, When } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "./agent.css";
import "../core/controls.css";
import { NativeSelect, Input } from "../../foundation/Input.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "../revise/ask.css";

/* ---------- 谁在操作 ---------- */

export interface ControlBannerProps extends RootProps {
  /** working 助手在动手   waiting 停下来等你   handed 交给你了   done 做完了 */
  state: "working" | "waiting" | "handed" | "done";
  actor?: Actor | undefined;
  /** 此刻在做的事，例如“正在填写收货地址”。 */
  doing?: string | undefined;
  /** 自己来操作。 */
  onTakeOver?: (() => unknown) | undefined;
  /** 交还给助手继续。 */
  onHandBack?: (() => unknown) | undefined;
  onStop?: (() => unknown) | undefined;
}

/** 画面上方的一条：现在是谁在操作，随时可以接过来或叫停。 */
export function ControlBanner({ state, actor, doing, onTakeOver, onHandBack, onStop, className, style, ref }: ControlBannerProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  const name = actor?.name ?? t.agent.assistant;
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-control-banner", className)} data-state={state}>
      <Icon name={state === "handed" ? "person" : state === "waiting" ? "circlePause" : state === "done" ? "check" : "sparkle"} size="md" />
      <span role="status"><b>{t.agent.states[state](name)}</b>{doing && <span className={state === "working" ? "du-artifacts-shimmer" : undefined}>{doing}</span>}</span>
      {act.error && <span role="alert">{act.error}</span>}
      {(state === "working" || state === "waiting") && onTakeOver && <Button size="xs" onClick={() => void act.run(onTakeOver)}>{t.agent.takeOver}</Button>}
      {state === "handed" && onHandBack && <Button size="xs" variant="solid" onClick={() => void act.run(onHandBack)}>{t.agent.handBack}</Button>}
      {(state === "working" || state === "waiting") && onStop && <IconButton icon="stop" label={t.agent.stop} size="xs" busy={act.busy} onClick={() => void act.run(onStop)} />}
    </div>
  );
}

export interface AgentPointerProps extends RootProps<HTMLSpanElement> {
  /** 0 到 1，画面里的位置。undefined 就不显示。 */
  at: { x: number; y: number } | undefined;
  name?: string | undefined;
  /** 每按一次就加一，画一圈涟漪。 */
  clicks?: number | undefined;
  /** 正在打的字。 */
  typing?: string | undefined;
}

/** 助手的指针。和你自己的鼠标样子不同，不会认错。 */
export function AgentPointer({ at, name, clicks = 0, typing, className, style, ref }: AgentPointerProps) {
  if (!at) return null;
  return (
    <span ref={ref} aria-hidden="true" className={cx("du-artifacts-agent-pointer", className)} style={{ left: `${at.x * 100}%`, top: `${at.y * 100}%`, ...style } as CSSProperties}>
      {clicks > 0 && <i key={clicks} />}
      <svg width="20" height="22" viewBox="0 0 20 22"><path d="M2.5 1.8 17 9.6a.9.9 0 0 1-.2 1.7l-5.9 1.5-3 5.4a.9.9 0 0 1-1.7-.2L1.3 2.8a.9.9 0 0 1 1.2-1Z" /></svg>
      {(typing || name) && <span>{typing ?? name}</span>}
    </span>
  );
}

/* ---------- 助手做过的事 ---------- */

export type BrowserActionKind = "open" | "click" | "type" | "select" | "scroll" | "read" | "shot" | "wait" | "submit" | "upload" | "download" | "script" | "tab";

export interface BrowserAction {
  id: string;
  kind: BrowserActionKind;
  /** 一句话说做了什么。 */
  text: string;
  status?: "running" | "done" | "failed" | "waiting" | "denied";
  address?: string;
  at?: When;
  error?: string;
  /** 当时的画面。 */
  shot?: ReactNode;
}

const actionIcons: Record<BrowserActionKind, IconName> = {
  open: "globe", click: "target", type: "keyboard", select: "checklist", scroll: "arrowDown", read: "eye", shot: "image", wait: "clock", submit: "send", upload: "upload", download: "download", script: "code", tab: "panelLeft",
};

/** 助手在网页上一步步做了什么。换了网站时插一行网站名。 */
export function BrowserActivity({ actions, onOpenShot, className, style }: { actions: readonly BrowserAction[]; onOpenShot?: ((action: BrowserAction) => void) | undefined } & Pick<RootProps, "className" | "style">) {
  const t = useArtifactWords();
  if (actions.length === 0) return <Empty style={style} icon="globe" title={t.agent.noActions} />;
  return (
    <ol style={style} className={cx("du-artifacts-activity", className)} aria-label={t.agent.activity}>
      {actions.map((action, index) => {
        const host = action.address ? hostOf(action.address) : undefined;
        const before = actions.slice(0, index).findLast((item) => item.address)?.address;
        const status = action.status ?? "done";
        return (
          <li key={action.id} data-status={status}>
            {host && host !== (before && hostOf(before)) && <span className="du-artifacts-activity-site">{host}</span>}
            <div>
              <Icon name={status === "failed" ? "alert" : status === "denied" ? "ban" : actionIcons[action.kind]} size="sm" label={t.agent.kinds[action.kind]} />
              <div>
                <p className={status === "running" ? "du-artifacts-shimmer" : undefined}>{action.text}</p>
                {status === "waiting" && <small>{t.agent.waiting}</small>}
                {status === "denied" && <small>{t.agent.denied}</small>}
                {action.error && <small data-problem>{action.error}</small>}
                {action.shot && <button type="button" aria-label={t.agent.openShot} disabled={!onOpenShot} onClick={() => onOpenShot?.(action)}>{action.shot}</button>}
              </div>
              {action.at !== undefined && <Timestamp at={action.at} />}
            </div>
          </li>
        );
      })}
    </ol>
  );
}

/* ---------- 网站操作确认 ---------- */

export type SiteActionKind = "open" | "read" | "click" | "type" | "submit" | "upload" | "download" | "login" | "purchase" | "delete" | "publish" | "script";

export interface SiteField {
  label: string;
  value: string;
  /** 不该直接显示的内容，例如密码。默认遮住，可以点开。 */
  secret?: boolean;
}

export interface SiteAction {
  id: string;
  kind: SiteActionKind;
  /** 目标网站的完整地址。 */
  address: string;
  /** 助手想做什么，一句话。 */
  title: string;
  /** 为什么要做。 */
  reason?: string;
  icon?: IconSource;
  by?: Actor;
  /** 将要发出去的内容，原样列出。 */
  fields?: readonly SiteField[];
  files?: readonly string[];
  /** 要付的钱，单独写大。 */
  amount?: string;
  /** high 标记需要核对的操作，如付款和删除。 */
  risk?: "low" | "medium" | "high";
  expiresAt?: When;
  status?: "pending" | "allowed" | "denied" | "expired" | "superseded";
  /** 决定之后留下的一句话。 */
  note?: string;
}

export type SiteAllowance = "once" | "session" | "always";

export interface SiteActionRequestProps {
  action: SiteAction;
  onAllow: (action: SiteAction, allowance: SiteAllowance) => unknown;
  onDeny: (action: SiteAction, reason: string) => unknown;
  /** 由宿主给出的范围。空数组不提供允许操作。 */
  allowances?: readonly SiteAllowance[] | undefined;
  /** 当时的画面，可以圈出要点的地方。 */
  preview?: ReactNode;
  /** 自己去做这一步。 */
  onTakeOver?: (() => unknown) | undefined;
  className?: string | undefined;
}

const siteIcons: Record<SiteActionKind, IconName> = {
  open: "globe", read: "eye", click: "target", type: "keyboard", submit: "send", upload: "upload", download: "download", login: "key", purchase: "box", delete: "trash", publish: "share", script: "code",
};

/**
 * 助手要在网站上做一件事，先问你。
 * 写清楚在哪个网站、发出去什么、撤不撤得回；默认焦点不在“允许”上，免得顺手一按就过了。
 */
export function SiteActionRequest(props: SiteActionRequestProps) {
  return <SiteDecision key={props.action.id} {...props} />;
}

function SiteDecision({ action, onAllow, onDeny, allowances, preview, onTakeOver, className }: SiteActionRequestProps) {
  const t = useArtifactWords();
  const id = useId();
  const risk = action.risk ?? "medium";
  const high = risk === "high";
  const choices: readonly SiteAllowance[] = allowances ?? (high ? ["once"] : ["once", "session", "always"]);
  const [choice, setAllowance] = useState<SiteAllowance>();
  const allowance = choice && choices.includes(choice) ? choice : choices[0];
  const [checked, setChecked] = useState(false);
  const [saying, setSaying] = useState(false);
  const [reason, setReason] = useState("");
  const act = useAct((work: () => unknown) => work());
  const card = useRef<HTMLElement>(null);
  const deadline = action.expiresAt === undefined ? undefined : new Date(action.expiresAt).getTime();
  const pendingNow = (action.status ?? "pending") === "pending";
  const now = useNow(deadline !== undefined && pendingNow ? 1000 : 0);
  const left = deadline === undefined ? undefined : Math.ceil((deadline - now) / 1000);
  const status = pendingNow && left !== undefined && left <= 0 ? "expired" : action.status ?? "pending";
  const host = hostOf(action.address);
  useEffect(() => { if (status === "pending") announce(t.site.asks(host, action.title)); }, [action.id, status, host, action.title, t.site]);

  if (status !== "pending") {
    return (
      <section aria-label={action.title} className={cx("du-artifacts-site du-artifacts-site-settled", className)} data-status={status}>
        <Icon name={status === "allowed" ? "check" : status === "denied" ? "ban" : "clock"} size="md" />
        <p><b>{t.site.settled[status]}</b>{action.title}<small>{[host, action.note].filter(Boolean).join(" · ")}</small></p>
      </section>
    );
  }
  const allow = () => { if (allowance && (!high || checked)) void act.run(() => onAllow(action, allowance)); };
  const deny = () => void act.run(() => onDeny(action, reason.trim()));
  return (
    <section ref={card} tabIndex={-1} aria-labelledby={`${id}-title`} className={cx("du-artifacts-site", className)} data-risk={risk}
      onKeyDown={(event) => {
        if (isComposing(event) || event.defaultPrevented) return;
        if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !saying) { event.preventDefault(); allow(); }
      }}>
      <header>
        <span>{renderIcon(action.icon ?? siteIcons[action.kind], "lg")}</span>
        <div>
          <h3 id={`${id}-title`}>{action.title}</h3>
          <p title={action.address}><b>{host}</b>{action.address.replace(/^[a-z]+:\/\//iu, "").slice(host.length).replace(/^\/$/u, "")}</p>
        </div>
        <small data-risk={risk}>{t.site.kinds[action.kind]}</small>
      </header>
      {action.reason && <p className="du-artifacts-site-reason">{action.by && <Byline actor={action.by} size="xs" nameless />}{action.reason}</p>}
      {action.amount && <p className="du-artifacts-site-amount">{action.amount}</p>}
      {preview && <div className="du-artifacts-site-preview">{preview}</div>}
      {action.fields?.length ? (
        <dl aria-label={t.site.sends}>{action.fields.map((field) => <div key={field.label}><dt>{field.label}</dt><dd>{field.secret ? <Secret value={field.value} label={field.label} /> : field.value}</dd></div>)}</dl>
      ) : null}
      {action.files?.length ? <ul aria-label={t.site.files}>{action.files.map((file) => <li key={file}><Icon name="file" size="sm" />{file}</li>)}</ul> : null}
      {allowance && high && (
        <label className="du-artifacts-site-check"><CheckInput checked={checked} onChange={setChecked} />{t.site.checked[action.kind === "purchase" ? "purchase" : action.kind === "delete" ? "delete" : "other"]}</label>
      )}
      {act.error && <p role="alert" className="du-artifacts-site-problem">{act.error}</p>}
      {saying ? (
        <div className="du-artifacts-site-say">
          <Input autoFocus value={reason} aria-label={t.site.why} placeholder={t.site.why} onChange={setReason}
            onKeyDown={(event) => { if (isComposing(event)) return; if (event.key === "Enter") { event.preventDefault(); event.stopPropagation(); deny(); } if (event.key === "Escape") { event.preventDefault(); event.stopPropagation(); setSaying(false); } }} />
          <Button size="sm" variant="ghost" onClick={() => setSaying(false)}>{t.common.back}</Button>
          <Button size="sm" tone="danger" busy={act.busy} onClick={deny}>{t.site.deny}</Button>
        </div>
      ) : (
        <footer>
          {allowance && <Button size="sm" variant="solid" tone={high ? "danger" : "accent"} shortcut="mod+enter" busy={act.busy} disabled={high && !checked} onClick={allow}>{t.site.allow[action.kind === "purchase" ? "purchase" : action.kind === "delete" ? "delete" : "other"]}</Button>}
          {allowance && choices.length > 1 && <NativeSelect size="sm" bare label={t.site.howLong} value={allowance} options={choices.map((value) => ({ value, label: t.site.allowance[value](host) }))} onChange={(value) => setAllowance(value)} />}
          <Button size="sm" disabled={act.busy} onClick={() => setSaying(true)}>{t.site.deny}</Button>
          <span />
          {left !== undefined && <time role="timer" aria-label={t.site.left(clock(left))}>{clock(left)}</time>}
          {onTakeOver && <Button size="sm" variant="ghost" disabled={act.busy} onClick={() => void act.run(onTakeOver)}>{t.site.myself}</Button>}
        </footer>
      )}
    </section>
  );
}

function Secret({ value, label }: { value: string; label: string }) {
  const t = useArtifactWords();
  const [shown, setShown] = useState(false);
  return <span className="du-artifacts-site-secret">{shown ? value : "••••••••"}<IconButton icon={shown ? "eyeOff" : "eye"} label={shown ? t.site.hide(label) : t.site.show(label)} size="xs" onClick={() => setShown(!shown)} /></span>;
}

/* ---------- 先看计划 ---------- */

export interface SitePlan {
  title: string;
  steps: readonly string[];
  /** 会去的网站。 */
  sites: readonly { address: string; why?: string }[];
  /** 不会做的事，说明白边界。 */
  avoids?: readonly string[];
}

/** 动手之前把整个计划摆出来：去哪些网站、做哪几步、绝不做什么。点头之后，计划内的不再一件件问。 */
export function SitePlanRequest({ plan, onApprove, onDeny, onEdit, className, style, ref }: { plan: SitePlan; onApprove: (sites: string[]) => unknown; onDeny: () => unknown; onEdit?: (() => void) | undefined } & RootProps<HTMLElement>) {
  const t = useArtifactWords();
  const [skipped, setSkipped] = useState<ReadonlySet<string>>(new Set());
  const act = useAct((work: () => unknown) => work());
  const kept = plan.sites.filter((site) => !skipped.has(site.address));
  return (
    <section style={style} ref={ref} aria-label={plan.title} className={cx("du-artifacts-site du-artifacts-plan", className)}>
      <header><span><Icon name="checklist" size="lg" /></span><div><h3>{plan.title}</h3><p>{t.site.planAbout}</p></div></header>
      <ol>{plan.steps.map((step, index) => <li key={index}>{step}</li>)}</ol>
      <div role="group" aria-label={t.site.planSites}>
        <h4>{t.site.planSites}</h4>
        {plan.sites.map((site) => (
          <label key={site.address}><CheckInput checked={!skipped.has(site.address)} onChange={() => setSkipped((old) => { const next = new Set(old); if (!next.delete(site.address)) next.add(site.address); return next; })} />
            <span>{hostOf(site.address)}{site.why && <small>{site.why}</small>}</span></label>
        ))}
      </div>
      {plan.avoids?.length ? <div><h4>{t.site.planAvoids}</h4><ul>{plan.avoids.map((item) => <li key={item}><Icon name="ban" size="sm" />{item}</li>)}</ul></div> : null}
      {act.error && <p role="alert" className="du-artifacts-site-problem">{act.error}</p>}
      <footer>
        <Button size="sm" variant="solid" busy={act.busy} disabled={kept.length === 0} onClick={() => void act.run(() => onApprove(kept.map((site) => site.address)))}>{t.site.planApprove}</Button>
        <Button size="sm" disabled={act.busy} onClick={() => void act.run(onDeny)}>{t.site.deny}</Button>
        <span />
        {onEdit && <Button size="sm" variant="ghost" onClick={onEdit}>{t.site.planEdit}</Button>}
      </footer>
    </section>
  );
}

/* ---------- 每个网站的规矩 ---------- */

export interface SiteRule {
  id: string;
  host: string;
  icon?: IconSource;
  rule: "ask" | "allow" | "block";
  /** 由管理策略定的，自己改不了。 */
  locked?: boolean;
  lastUsed?: When;
}

/** 哪些网站可以直接操作、哪些要问、哪些不许去。 */
export function SiteRuleList({ rules, onChange, onRemove, onAdd, className, style, ref }: { rules: readonly SiteRule[]; onChange: (rule: SiteRule, next: SiteRule["rule"]) => unknown; onRemove?: ((rule: SiteRule) => unknown) | undefined; onAdd?: ((host: string) => unknown) | undefined } & RootProps) {
  const t = useArtifactWords();
  const [text, setText] = useState("");
  const act = useAct((work: () => unknown) => work());
  const add = async () => {
    const raw = text.trim();
    if (!raw || !onAdd) return;
    if (await act.run(() => onAdd(hostOf(raw.includes("://") ? raw : `https://${raw}`)))) setText("");
  };
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-rules", className)}>
      {onAdd && (
        <div>
          <Input value={text} aria-label={t.site.addSite} placeholder="example.com" onChange={setText} onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); void add(); } }} />
          <Button disabled={!text.trim()} busy={act.busy} onClick={() => void add()}>{t.site.addSite}</Button>
        </div>
      )}
      {act.error && <p role="alert">{act.error}</p>}
      {rules.length === 0 ? <p className="du-artifacts-quiet">{t.site.noRules}</p> : (
        <ul>
          {rules.map((rule) => (
            <li key={rule.id}>
              {renderIcon(rule.icon ?? "globe", "md")}
              <span>{rule.host}{rule.lastUsed !== undefined && <small>{t.app.used} <Timestamp at={rule.lastUsed} /></small>}</span>
              {rule.locked
                ? <span className="du-artifacts-rules-locked"><Icon name="lock" size="sm" />{t.site.rules[rule.rule]}<small>{t.site.locked}</small></span>
                : <NativeSelect size="sm" bare label={t.site.ruleOf(rule.host)} value={rule.rule} options={(["ask", "allow", "block"] as const).map((value) => ({ value, label: t.site.rules[value] }))} onChange={(next) => void act.run(() => onChange(rule, next))} />}
              {onRemove && !rule.locked && <IconButton icon="close" label={t.site.removeRule(rule.host)} size="xs" onClick={() => void act.run(() => onRemove(rule))} />}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
