// 连接器的配置。已经连上的在一页里改，新的一步一步来。两边用同样的几块。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState, type ComponentType, type ReactNode } from "react";
import { forgetSecrets } from "../core/fields.ts";
import { compareScopes, settleScopes } from "../core/scopes.ts";
import { nextStep, usable } from "../core/state.ts";
import type { AccessScope, CheckStep, Connector, ConnectorDraft, ConnectorHandlers, FieldValues, Moment, Place, SignInAttempt, SignInHandlers } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { useReport } from "../parts/act.ts";
import { Emblem, Handle, LinkStatus, ManagedMark, Panel, ProblemText, Trouble, problemTone } from "../parts/Bits.tsx";
import { ConfigFields, useConfigForm, type FieldEditorProps } from "../parts/Fields.tsx";
import { usePhase } from "../parts/phase.ts";
import type { SecretFieldProps } from "../parts/Secret.tsx";
import { Button, Checkbox, Disclosure, Icon, IconButton, Menu, RadioGroup, Steps, Timestamp, renderIcon, useConfirm, type MenuEntry } from "../parts/shared.ts";
import { SignIn } from "../signin/SignIn.tsx";
import { ConnectionCheck } from "./ConnectionCheck.tsx";
import { ScopePicker, ScopeSummary } from "./Scopes.tsx";
import { ToolAccess, usualRule } from "./ToolAccess.tsx";
import "../styles/base.css";
import "../styles/connectors.css";

export const emptyDraft: ConnectorDraft = { values: {}, scopes: [], tools: {}, places: null };
const parts = ["values", "scopes", "tools", "places"] as const;
const same = (a: unknown, b: unknown) => JSON.stringify(a) === JSON.stringify(b);
const nothing: readonly AccessScope[] = [];

export interface AllowedPlacesProps extends RootProps {
  places: readonly Place[];
  /** null 是到处都能用。 */
  value: readonly string[] | null;
  onChange: (value: readonly string[] | null) => void;
  disabled?: boolean;
}

/** 在哪些地方能用。 */
export function AllowedPlaces({ places, value, onChange, disabled, className, style, ref }: AllowedPlacesProps) {
  const w = useAccessWords().connectors;
  return (
    <div style={style} ref={ref} className={cx("du-identity-places", className)}>
      <RadioGroup aria-label={w.places} layout="inline" disabled={disabled} value={value === null ? "all" : "some"} options={[{ value: "all", label: w.everywhere }, { value: "some", label: w.onlyIn }]} onChange={(next: string) => onChange(next === "all" ? null : [])} />
      {value !== null && (
        <ul>
          {places.map((place) => <li key={place.id}><Checkbox label={<span className="du-identity-scope-name">{renderIcon(place.icon ?? "folder", "md")}{place.name}</span>} description={place.unavailable ?? place.description} disabled={disabled || !!place.unavailable} checked={value.includes(place.id)}
            onChange={(on: boolean) => onChange(places.filter((one) => (one.id === place.id ? on : value.includes(one.id))).map((one) => one.id))} /></li>)}
          {value.length === 0 && <li className="du-identity-note" data-tone="warning">{w.nowhere}</li>}
        </ul>
      )}
    </div>
  );
}

interface Shared extends ConnectorHandlers {
  connector: Connector;
  /** 试连接的结果，由宿主推进。 */
  check?: { steps: readonly CheckStep[]; running?: boolean; at?: Moment };
  recognize?: SecretFieldProps["recognize"];
  fieldRenderers?: Readonly<Record<string, ComponentType<FieldEditorProps>>>;
}

export interface ConnectorSettingsProps extends Shared, RootProps<HTMLElement> {
  /** 现在生效的配置。宿主保存后给新的，草稿就跟上。 */
  saved: ConnectorDraft;
  children?: ReactNode;
}

/** 已连上的连接器：处境、账号、配置、授权、每个工具、在哪里用、试一下。改过的要保存才算。 */
export function ConnectorSettings({ connector, saved, check, recognize, fieldRenderers, children, className, style, ref, ...acts }: ConnectorSettingsProps) {
  const words = useAccessWords(), w = words.connectors, report = useReport<ConnectorHandlers>(acts), [ask, question] = useConfirm();
  const { id, fields = [], scopes = nothing, tools = [], places = [], methods = [] } = connector, locked = !!connector.managed;
  const [draft, setDraft] = useState(saved), [base, setBase] = useState(saved);
  if (!same(base, saved)) { setBase(saved); setDraft(saved); }
  const form = useConfigForm({ fields, initial: saved.values, values: draft.values, onChange: (values) => setDraft((was) => ({ ...was, values })) });
  /** 改了又改回去就不算改过：次序不同、把默认的写明，都还是原来的意思。 */
  const moved = (part: keyof ConnectorDraft) => (part === "values" ? form.dirty : part === "tools" ? tools.some((tool) => (draft.tools[tool.id] ?? usualRule(tool)) !== (saved.tools[tool.id] ?? usualRule(tool))) : !same(draft[part]?.toSorted(), saved[part]?.toSorted()));
  const changed = parts.filter(moved), added = compareScopes(saved.scopes, draft.scopes).added.length;
  const step = nextStep(connector.state), signIn = () => report.send("onSignIn", [draft.scopes], "link");
  const entries: MenuEntry[] = [
    ...(methods.length && connector.account && report.takes("onSignIn") ? [{ id: "switch", label: w.otherAccount, icon: <Icon name="person" />, onSelect: signIn }] : []),
    ...(methods.length && connector.account && report.takes("onSignOut") ? [{ id: "out", label: w.signOut, icon: <Icon name="logout" />, onSelect: () => report.send("onSignOut", [], "link") }] : []),
    { type: "separator" as const },
    ...(locked || !report.takes("onRemove") ? [] : [{ id: "remove", label: w.remove, icon: <Icon name="trash" />, danger: true, onSelect: () => void ask({ title: w.removeAsk(connector.name), description: w.removeDetail, confirmLabel: w.remove, tone: "danger", onConfirm: () => report.send("onRemove", [], "link") }) }]),
  ];
  return (
    <Panel className={className} style={style} ref={ref} aria-label={connector.name}>
      <div className="du-identity-hero">
        <Emblem name={connector.name} icon={connector.icon} hue={connector.hue} size="xl" />
        <div>
          <strong>{connector.name}</strong>
          <span className="du-identity-item-detail">{connector.by && <span>{connector.by}</span>}{connector.account && <span>{connector.account.name}</span>}{connector.account?.handle && <Handle>{connector.account.handle}</Handle>}{connector.expiresAt !== undefined && <span>{words.accounts.expiresAt} <Timestamp at={connector.expiresAt} /></span>}{connector.managed && <ManagedMark managed={connector.managed} />}</span>
        </div>
        <div className="du-identity-acts">
          <LinkStatus state={connector.state} />
          {step && step !== "enable" && step !== "check" && report.takes("onSignIn") && <Button size="sm" variant="solid" busy={report.busy("link")} onClick={signIn}>{words.next[step]}</Button>}
          {entries.length > 1 && <Menu label={w.more(connector.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(connector.name)} />} />}
        </div>
      </div>
      {connector.error && <ProblemText error={connector.error} tone={problemTone(connector.state)} />}
      <Trouble of={report} at="link" />
      {fields.length > 0 && <Disclosure variant="boxed" icon="sliders" title={w.fields} defaultOpen={Object.keys(form.problems).length > 0}><ConfigFields form={form} disabled={locked} recognize={recognize} renderers={fieldRenderers} /></Disclosure>}
      {scopes.length > 0 && <Disclosure variant="boxed" icon="shieldCheck" title={words.scopes.title} description={<ScopeSummary scopes={scopes} value={draft.scopes} />}>
        <ScopePicker scopes={scopes} presets={connector.presets} value={draft.scopes} granted={saved.scopes} disabled={locked} onChange={(next) => setDraft({ ...draft, scopes: next })} />
      </Disclosure>}
      {tools.length > 0 && <Disclosure variant="boxed" icon="tool" title={words.tools.title} description={words.tools.count(tools.length)}>
        <ToolAccess tools={tools} value={draft.tools} scopes={scopes} granted={scopes.length ? draft.scopes : undefined} onChange={locked ? undefined : (next) => setDraft({ ...draft, tools: next })} />
      </Disclosure>}
      {places.length > 0 && <Disclosure variant="boxed" icon="folder" title={w.places} description={draft.places === null ? w.everywhere : words.common.list(places.filter((place) => draft.places!.includes(place.id)).map((place) => place.name)) || w.nowhereShort}>
        <AllowedPlaces places={places} value={draft.places} disabled={locked} onChange={(next) => setDraft({ ...draft, places: next })} />
      </Disclosure>}
      {check && <ConnectionCheck steps={check.steps} busy={check.running || report.busy("check")} checkedAt={check.at} {...(report.takes("onCheck") ? { onRun: () => report.send("onCheck", [draft], "check") } : {})} {...(report.takes("onFix") ? { onFix: (at, fix) => report.send("onFix", [at, fix], "check") } : {})} />}
      <Trouble of={report} at="check" />
      {children}
      {changed.length > 0 && (
        <div className="du-identity-save">
          <span role="status">{w.changed(changed.map((part) => w.parts[part]))}{added > 0 && methods.length > 0 && <small>{w.needConsent(added, connector.name)}</small>}</span>
          <Trouble of={report} at="save" />
          <Button size="sm" variant="ghost" disabled={report.busy("save")} onClick={() => { setDraft(saved); report.clear("save"); }}>{w.discard}</Button>
          <Button size="sm" variant="solid" busy={report.busy("save")} onClick={() => form.submit((values) => report.send("onSave", [{ ...draft, values }, changed], "save", () => setDraft((was) => ({ ...was, values: forgetSecrets(fields, was.values) }))))}>{w.save}</Button>
        </div>
      )}
      {question}
    </Panel>
  );
}

type Stage = "fields" | "access" | "sign-in" | "check";

export interface ConnectorSetupProps extends Omit<Shared, "onSignIn" | "onSignOut" | "onRemove">, RootProps {
  initial?: ConnectorDraft;
  attempt?: SignInAttempt;
  /** 登录那一步的回调，和 `SignIn` 的一样。 */
  signIn: SignInHandlers;
  onCancel?: () => void;
}

/** 接一个新的：填配置，选权限，登录，试一下。先选权限再登录，去厂家那边只要确认一次。没有的步骤自己跳过。 */
export function ConnectorSetup({ connector, initial = emptyDraft, attempt, signIn, onCancel, check, recognize, fieldRenderers, className, style, ref, ...acts }: ConnectorSetupProps) {
  const words = useAccessWords(), w = words.connectors, report = useReport<ConnectorHandlers>(acts);
  const { id, fields = [], scopes = nothing, tools = [], places = [], methods = [] } = connector;
  const stages: Stage[] = [...(fields.length ? ["fields" as const] : []), ...(scopes.length || tools.length || places.length ? ["access" as const] : []), ...(methods.length ? ["sign-in" as const] : []), "check"];
  const [draft, setDraft] = useState<ConnectorDraft>(() => ({ ...initial, scopes: settleScopes(scopes, initial.scopes) })), [stage, setStage] = useState<Stage>(stages[0]!);
  const form = useConfigForm({ fields, initial: initial.values, values: draft.values, onChange: (values: FieldValues) => setDraft((was) => ({ ...was, values })) });
  const at = Math.max(0, stages.indexOf(stage)), signedIn = usable(connector.state), box = usePhase(stage, w.stages[stage]);
  const run = () => report.send("onCheck", [draft], "check");
  const go = (by: 1 | -1) => { const next = stages[at + by]; if (!next) return; setStage(next); if (next === "check" && !check?.steps.length) run(); };
  const next = () => (stage === "fields" ? form.submit((values) => { setDraft((was) => ({ ...was, values })); go(1); }) : go(1));
  const failed = check?.steps.some((step) => step.state === "failed"), passed = !!check?.steps.length && !check.running && !failed && check.steps.every((step) => step.state !== "waiting" && step.state !== "running");
  return (
    <div style={style} ref={ref} className={cx("du-identity du-identity-setup", className)}>
      {stages.length > 1 && <Steps label={w.setup(connector.name)} current={stage} size="sm" onSelect={(to: string) => setStage(to as Stage)} items={stages.map((one) => ({ id: one, label: w.stages[one], busy: one === "check" && check?.running, state: one === "check" && failed ? "failed" as const : undefined }))} />}
      <div {...box} className="du-identity-setup-body" role="group" aria-label={w.stages[stage]}>
        {stage === "fields" && <ConfigFields form={form} recognize={recognize} renderers={fieldRenderers} />}
        {stage === "access" && <>
          {scopes.length > 0 && <ScopePicker scopes={scopes} presets={connector.presets} value={draft.scopes} onChange={(value) => setDraft({ ...draft, scopes: value })} />}
          {tools.length > 0 && <Disclosure variant="boxed" icon="tool" title={words.tools.title} description={words.tools.count(tools.length)}><ToolAccess tools={tools} scopes={scopes} value={draft.tools} granted={scopes.length ? draft.scopes : undefined} onChange={(value) => setDraft({ ...draft, tools: value })} /></Disclosure>}
          {places.length > 0 && <section><h4>{w.places}</h4><AllowedPlaces places={places} value={draft.places} onChange={(value) => setDraft({ ...draft, places: value })} /></section>}
        </>}
        {stage === "sign-in" && (signedIn && !attempt
          ? <p className="du-identity-waiting"><Icon name="success" size="md" />{w.signedInAs(connector.account?.name ?? connector.name)}</p>
          : <SignIn provider={{ id, name: connector.name, icon: connector.icon, hue: connector.hue, methods }} attempt={attempt} hideHeader recognize={recognize} finishLabel={w.next}
            {...signIn} onFinish={(id) => { const answer = signIn.onFinish(id); go(1); return answer; }} />)}
        {stage === "check" && <ConnectionCheck steps={check?.steps ?? []} busy={check?.running || report.busy("check")} checkedAt={check?.at} onRun={run} onFix={(step, fix) => report.send("onFix", [step, fix], "check")} />}
      </div>
      <Trouble of={report} at="check" /><Trouble of={report} at="save" />
      <footer className="du-identity-acts">
        {at > 0 ? <Button variant="ghost" onClick={() => go(-1)}>{w.back}</Button> : onCancel && <Button variant="ghost" onClick={onCancel}>{words.common.cancel}</Button>}
        {stage !== "check" ? <Button variant="solid" disabledReason={stage === "sign-in" && !signedIn ? w.signInFirst : undefined} onClick={next}>{w.next}</Button>
          : <Button variant="solid" busy={report.busy("save")} disabledReason={check?.running ? words.check.running : undefined} onClick={() => report.send("onSave", [draft, parts], "save")}>{passed ? w.enable : w.enableAnyway}</Button>}
      </footer>
    </div>
  );
}
