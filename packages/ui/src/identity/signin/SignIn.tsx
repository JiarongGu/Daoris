// 登录一家。选方法、开始、等、选工作区、成功或失败，都在这一块里走完。登录方法是数据，新的流程用 renderers 接进来。
import { useMemo, useState, type ComponentType, type ReactNode } from "react";
import type { FieldSpec, FieldValues, Provider, Report, SignInAttempt, SignInChoice, SignInEvent, SignInMethod } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport, type Reporting } from "../parts/act.ts";
import { Emblem, Handle, ProblemText, Trouble } from "../parts/bits.tsx";
import { ConfigFields, useConfigForm, type FieldEditorProps } from "../parts/fields.tsx";
import { usePhase } from "../parts/phase.ts";
import type { SecretFieldProps } from "../parts/secret.tsx";
import { Badge, Button, CopyButton, Dialog, Icon, RadioGroup, Spinner, cx, renderIcon, type IconName } from "../parts/shared.ts";
import { BrowserWait, DeviceCode } from "./DeviceCode.tsx";
import "../styles/base.css";
import "../styles/signin.css";

const kindIcon: Readonly<Record<string, IconName>> = { browser: "globe", device: "monitor", secret: "key", form: "edit", command: "terminal", import: "download" };

export interface MethodPickerProps {
  methods: readonly SignInMethod[];
  value: string | null;
  onChange: (method: string) => void;
  disabled?: boolean;
  /** 读屏听到的名字。 */
  label?: string;
}

/** 挑一种登录方法。不能用的也列出来，写明为什么。 */
export function MethodPicker({ methods, value, onChange, disabled, label }: MethodPickerProps) {
  const words = useAccessWords().signIn;
  return <RadioGroup look="cards" aria-label={label ?? words.chooseMethod} value={value} onValueChange={onChange} disabled={disabled} options={methods.map((method) => ({
    value: method.id, label: method.title, icon: renderIcon(method.icon ?? kindIcon[method.kind] ?? "key", "md"),
    description: method.unavailable ?? method.detail, note: method.note, disabled: !!method.unavailable,
  }))} />;
}

export interface MethodBodyProps {
  provider: Provider;
  method: SignInMethod;
  /** 已经开始的那一次。没有就是还没开始。 */
  attempt?: SignInAttempt;
  busy: boolean;
  start: (values?: FieldValues) => void;
  report: Reporting<SignInEvent>;
}

export interface SignInProps {
  provider: Provider;
  attempt?: SignInAttempt;
  onEvent: Report<SignInEvent>;
  /** 给已有的账号重新登录。写了它，说法会变，事件里也带上它。 */
  account?: { id: string; name: string; handle?: string; method?: string };
  defaultMethod?: string;
  /** 为什么现在要登录，例如“发送这条消息需要它”。 */
  reason?: ReactNode;
  /** 按方法的 kind 接管开始前与等待中的画面。选工作区、成功与失败仍由这里画。 */
  renderers?: Readonly<Record<string, ComponentType<MethodBodyProps>>>;
  fieldRenderers?: Readonly<Record<string, ComponentType<FieldEditorProps>>>;
  recognize?: SecretFieldProps["recognize"];
  /** 完成后按钮上的字。 */
  finishLabel?: string;
  hideHeader?: boolean;
  className?: string;
}

export function SignIn({ provider, attempt: given, onEvent, account, defaultMethod, reason, renderers, fieldRenderers, recognize, finishLabel, hideHeader, className }: SignInProps) {
  const words = useAccessWords(), w = words.signIn, report = useReport(onEvent);
  const attempt = given && given.provider === provider.id && given.phase !== "cancelled" ? given : undefined;
  const first = provider.methods.find((method) => method.id === (defaultMethod ?? account?.method) && !method.unavailable) ?? provider.methods.find((method) => !method.unavailable);
  const [picked, pick] = useState<string>();
  const method = provider.methods.find((one) => one.id === (attempt?.method ?? picked)) ?? first;
  const phase = attempt?.phase ?? "idle";
  const box = usePhase(phase, phase === "idle" ? undefined : attempt?.message ?? w.phases[phase as keyof typeof w.phases]);
  const start = (values?: FieldValues) => {
    if (method) report.send({ type: "start", provider: provider.id, method: method.id, ...(values ? { values } : {}), ...(account ? { account: account.id } : {}) }, "start");
  };
  const open = (url: string) => { if (attempt) report.send({ type: "open", attempt: attempt.id, url }, "open"); };
  const Custom = method && renderers?.[method.kind];
  const busy = report.busy("start") || phase === "starting";
  const body = () => {
    if (!method) return <p className="du-identity-note">{provider.unavailable ?? w.noMethod}</p>;
    if (attempt?.phase === "done") return <Finished attempt={attempt} label={finishLabel} report={report} />;
    if (attempt?.phase === "choosing") return <Choosing attempt={attempt} report={report} />;
    if (attempt?.phase === "failed" || attempt?.phase === "expired" && !attempt.code) return <Stopped attempt={attempt} again={() => report.send({ type: "renew", attempt: attempt.id }, "renew")} other={provider.methods.length > 1} report={report} />;
    if (Custom) return <Custom provider={provider} method={method} attempt={attempt} busy={busy} start={start} report={report} />;
    if (!attempt) return <Start method={method} busy={busy} start={start} fieldRenderers={fieldRenderers} recognize={recognize} />;
    if ((attempt.phase === "waiting" || attempt.phase === "expired") && attempt.code && attempt.url) return <DeviceCode code={attempt.code} url={attempt.url} fullUrl={attempt.fullUrl} expiresAt={attempt.expiresAt} expired={attempt.phase === "expired" || undefined}
      message={attempt.message} busy={report.busy("renew")} onOpen={open} onRenew={() => report.send({ type: "renew", attempt: attempt.id }, "renew")} />;
    if (attempt.phase === "waiting" && attempt.url) return <BrowserWait url={attempt.url} expiresAt={attempt.expiresAt} message={attempt.message} onOpen={open}
      busy={report.busy("code")} onCode={attempt.paste ? (code) => report.send({ type: "code", attempt: attempt.id, code }, "code") : undefined} />;
    return <div className="du-identity-waiting" role="status"><Spinner size="sm" /><span>{attempt.message ?? w.phases[attempt.phase === "checking" ? "checking" : "starting"]}</span></div>;
  };
  const running = !!attempt && (attempt.phase === "starting" || attempt.phase === "waiting" || attempt.phase === "checking" || attempt.phase === "choosing" || attempt.phase === "expired");
  return (
    <div {...box} className={cx("du-identity du-identity-sign-in", className)} data-phase={phase}>
      {!hideHeader && (
        <header className="du-identity-sign-in-head">
          <Emblem name={provider.name} icon={provider.icon} hue={provider.hue} size="lg" />
          <div><strong>{account ? w.again(account.name) : w.title(provider.name)}</strong>{account?.handle ? <Handle>{account.handle}</Handle> : provider.detail && <small>{provider.detail}</small>}</div>
        </header>
      )}
      {reason && !attempt && <p className="du-identity-note">{reason}</p>}
      {!attempt && provider.methods.length > 1 && <MethodPicker methods={provider.methods} value={method?.id ?? null} onChange={pick} disabled={busy} />}
      {/* 换方法时表单重新开始，上一种填的密钥不留着 */}
      <div key={method?.id} className="du-identity-sign-in-body">{body()}</div>
      {["start", "renew", "code", "choose", "open", "cancel", "finish"].map((key) => <Trouble key={key} of={report} at={key} />)}
      {running && attempt && (
        <footer className="du-identity-acts">
          <Button size="sm" variant="ghost" busy={report.busy("cancel")} onClick={() => report.send({ type: "cancel", attempt: attempt.id }, "cancel")}>{provider.methods.length > 1 ? w.otherWay : words.common.cancel}</Button>
        </footer>
      )}
    </div>
  );
}

/** 开始之前：要填的填好，要跑的命令给出来，然后一个按钮。 */
function Start({ method, busy, start, fieldRenderers, recognize }: { method: SignInMethod; busy: boolean; start: (values?: FieldValues) => void; fieldRenderers: SignInProps["fieldRenderers"]; recognize: SignInProps["recognize"] }) {
  const w = useAccessWords().signIn, { kind, found = [] } = method;
  const fields = useMemo<readonly FieldSpec[]>(() => method.fields ?? (kind === "secret" ? [{ id: "secret", label: w.secret, kind: "secret", required: true }] : []), [method.fields, kind, w.secret]);
  const form = useConfigForm({ fields }), [from, setFrom] = useState<string | null>(found.find((one) => !one.unavailable)?.id ?? null);
  if (kind === "import" && !found.length) return <p className="du-identity-note">{w.nothingFound}</p>;
  const label = method.start ?? w.starts[kind as keyof typeof w.starts] ?? w.starts.form;
  return (
    <form className="du-identity-start" noValidate onSubmit={(event) => {
      event.preventDefault();
      event.stopPropagation();
      form.submit((values) => start(kind === "import" ? { ...values, found: from } : fields.length ? values : undefined));
    }}>
      {kind === "command" && method.command && <div className="du-identity-command"><Icon name="terminal" size="md" /><code>{method.command}</code><CopyButton value={method.command} label={w.copyCommand} /></div>}
      {kind === "import" && <Choices items={found} value={from} onChange={setFrom} label={w.found} />}
      {fields.length > 0 && <ConfigFields form={form} disabled={busy} renderers={fieldRenderers} recognize={recognize} />}
      <div className="du-identity-acts"><Button type="submit" variant="solid" data-start="" busy={busy} icon={kind === "browser" ? "external" : undefined} disabled={kind === "import" && !from}>{label}</Button></div>
    </form>
  );
}

function Choices({ items, value, onChange, label }: { items: readonly SignInChoice[]; value: string | null; onChange: (id: string) => void; label: string }) {
  return <RadioGroup look="cards" aria-label={label} value={value} onValueChange={onChange} options={items.map((item) => ({
    value: item.id, label: item.title, description: item.unavailable ?? item.detail, icon: item.icon && renderIcon(item.icon, "md"), disabled: !!item.unavailable,
  }))} />;
}

function Choosing({ attempt, report }: { attempt: SignInAttempt; report: Reporting<SignInEvent> }) {
  const w = useAccessWords().signIn, items = attempt.choices ?? [], [to, setTo] = useState<string | null>(items.find((one) => !one.unavailable)?.id ?? null);
  return (
    <>
      <p>{attempt.message ?? w.chooseWhere}</p>
      <Choices items={items} value={to} onChange={setTo} label={w.chooseWhere} />
      <div className="du-identity-acts"><Button variant="solid" data-start="" busy={report.busy("choose")} disabled={!to} onClick={() => { if (to) report.send({ type: "choose", attempt: attempt.id, choice: to }, "choose"); }}>{w.useThis}</Button></div>
    </>
  );
}

function Finished({ attempt, label, report }: { attempt: SignInAttempt; label?: string; report: Reporting<SignInEvent> }) {
  const w = useAccessWords().signIn, { account } = attempt;
  return (
    <div className="du-identity-finished">
      <Icon name="success" size="xl" />
      <strong>{w.connected}</strong>
      {account && <span className="du-identity-finished-who">{account.name}{account.plan && <Badge size="sm">{account.plan}</Badge>}{account.handle && <Handle>{account.handle}</Handle>}</span>}
      <Button variant="solid" data-start="" busy={report.busy("finish")} onClick={() => report.send({ type: "finish", attempt: attempt.id }, "finish")}>{label ?? w.finish}</Button>
    </div>
  );
}

function Stopped({ attempt, again, other, report }: { attempt: SignInAttempt; again: () => void; other: boolean; report: Reporting<SignInEvent> }) {
  const w = useAccessWords().signIn;
  return (
    <div className="du-identity-stopped">
      <ProblemText problem={attempt.problem ?? { title: w.phases[attempt.phase === "expired" ? "expired" : "failed"] }} />
      <div className="du-identity-acts">
        <Button variant="solid" icon="refresh" data-start="" busy={report.busy("renew")} onClick={again}>{w.tryAgain}</Button>
        <Button variant="ghost" busy={report.busy("cancel")} onClick={() => report.send({ type: "cancel", attempt: attempt.id }, "cancel")}>{other ? w.otherWay : w.startOver}</Button>
      </div>
    </div>
  );
}

export interface SignInDialogProps extends Omit<SignInProps, "hideHeader" | "className"> {
  open: boolean;
  /** 关掉窗口不等于取消。登录还在后台走，宿主可以在它完成时告诉人。 */
  onOpenChange: (open: boolean) => void;
}

export function SignInDialog({ open, onOpenChange, ...rest }: SignInDialogProps) {
  const w = useAccessWords().signIn, { provider, account } = rest;
  return (
    <Dialog open={open} onOpenChange={onOpenChange} width="md" title={account ? w.again(account.name) : w.title(provider.name)} description={account ? undefined : provider.detail}>
      <SignIn {...rest} hideHeader />
    </Dialog>
  );
}
