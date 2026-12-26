import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState, type ReactNode } from "react";
import { compareScopes, heaviest, settleScopes } from "../core/scopes.ts";
import type { AccessScope, IconSource, Place, ScopePreset } from "../core/types.ts";
import { useAccessWords } from "../Settings.tsx";
import { useReport } from "../parts/act.ts";
import { Emblem, Handle, Trouble } from "../parts/Bits.tsx";
import { Badge, Button, Disclosure, Field, Icon, Select } from "../parts/shared.ts";
import { ScopePicker, ScopeSummary } from "./Scopes.tsx";
import "../styles/base.css";
import "../styles/connectors.css";

export interface ConsentAnswer {
  scopes: readonly string[];
  /** 用哪个账号。 */
  account?: string;
  /** 只在哪里有效。null 是到处。 */
  place?: string | null;
  /** 多久有效，是宿主给的选项之一。 */
  duration?: string;
}

export interface ConsentPanelProps extends RootProps<HTMLElement> {
  /** 谁在要。 */
  requester: { name: string; icon?: IconSource; hue?: number; by?: string; /** 已核实过来源。 */ verified?: boolean };
  /** 要用的是什么，例如“北窗资料库”。 */
  target: { name: string; icon?: IconSource; hue?: number };
  scopes: readonly AccessScope[];
  /** 对方想要的。人可以在这里减，不能多给。 */
  asked: readonly string[];
  /** 之前已经同意的。给了就只强调多出来的。 */
  granted?: readonly string[];
  presets?: readonly ScopePreset[];
  /** 为什么要，由对方说。会标明这是对方的说法。 */
  reason?: string;
  accounts?: readonly { id: string; name: string; handle?: string; unavailable?: string }[];
  places?: readonly Place[];
  durations?: readonly { id: string; label: string; description?: string }[];
  onAllow: (answer: ConsentAnswer) => unknown;
  onDeny: () => unknown;
  children?: ReactNode;
}

/** 问一次授权：谁、要什么、用哪个账号、在哪里、多久。权限只能减不能加；地方和期限默认取第一项，请把最窄的排在最前。每次提问用新的 key。 */
export function ConsentPanel({ requester, target, scopes, asked, granted, presets, reason, accounts = [], places = [], durations = [], onAllow, onDeny, children, className, style, ref }: ConsentPanelProps) {
  const words = useAccessWords(), w = words.consent, report = useReport({ onAllow, onDeny }), offered = scopes.filter((scope) => asked.includes(scope.id) || scope.required);
  const [picked, pick] = useState<readonly string[]>(() => settleScopes(offered, asked));
  const [account, setAccount] = useState<string | null>(accounts.find((one) => !one.unavailable)?.id ?? null), [place, setPlace] = useState(places.find((one) => !one.unavailable)?.id ?? ""), [duration, setDuration] = useState<string | null>(durations[0]?.id ?? null);
  const added = granted ? compareScopes(granted, picked).added.length : picked.length, risk = heaviest(offered, picked), missing = accounts.length > 0 && !account ? w.needAccount : undefined;
  const mine = accounts.find((one) => one.id === account);
  const allow = () => report.send("onAllow", [{ scopes: picked, ...(account ? { account } : {}), ...(places.length ? { place: place || null } : {}), ...(duration ? { duration } : {}) }], "answer");
  return (
    <section style={style} ref={ref} className={cx("du-identity du-identity-consent", className)} aria-label={w.title(requester.name, target.name)}>
      <header>
        <span className="du-identity-pairing-marks"><Emblem name={requester.name} icon={requester.icon} hue={requester.hue} size="lg" /><Icon name="arrowRight" size="md" /><Emblem name={target.name} icon={target.icon} hue={target.hue} size="lg" /></span>
        <h3>{w.title(requester.name, target.name)}</h3>
        <p>{requester.by && <span>{w.by(requester.by)}</span>}<Badge size="sm" tone={requester.verified ? "success" : "warning"} icon={requester.verified ? "shieldCheck" : "warning"}>{requester.verified ? w.verified : w.unverified}</Badge></p>
        {reason && <blockquote><small>{w.theySay}</small>{reason}</blockquote>}
      </header>
      {granted ? <p className="du-identity-note">{added ? w.more(added) : w.noMore}</p> : <ScopeSummary scopes={offered} value={picked} />}
      <Disclosure title={w.choose} defaultOpen={!!granted || offered.length <= 5} variant="boxed"><ScopePicker scopes={offered} value={picked} onChange={pick} granted={granted} presets={presets} disabled={report.busy("answer")} /></Disclosure>
      {(accounts.length > 0 || places.length > 0 || durations.length > 0) && (
        <div className="du-identity-consent-terms">
          {accounts.length > 0 && <Field label={w.account} size="sm"><Select value={account} onChange={setAccount} placeholder={w.pickAccount} options={accounts.map((one) => ({ value: one.id, label: one.name, disabled: one.unavailable ?? false }))} /></Field>}
          {places.length > 0 && <Field label={w.place} size="sm"><Select value={place} onChange={(next: string | null) => setPlace(next ?? "")} options={[...places.map((one) => ({ value: one.id, label: one.name, description: one.description, disabled: one.unavailable ?? false })), { value: "", label: words.connectors.everywhere }]} /></Field>}
          {durations.length > 0 && <Field label={w.duration} size="sm"><Select value={duration} onChange={setDuration} options={durations.map((one) => ({ value: one.id, label: one.label, description: one.description }))} /></Field>}
        </div>
      )}
      {mine?.handle && <p className="du-identity-note">{w.as} <Handle>{mine.handle}</Handle></p>}
      {children}
      {risk === "admin" && <p className="du-identity-note" data-tone="danger"><Icon name="alert" size="sm" />{w.grave}</p>}
      <Trouble of={report} at="answer" />
      <footer className="du-identity-acts">
        <span className="du-identity-note">{w.canUndo}</span>
        <Button disabled={report.busy("answer")} onClick={() => report.send("onDeny", [], "answer")}>{granted ? w.keepOld : w.deny}</Button>
        <Button variant="solid" busy={report.busy("answer")} disabledReason={missing} onClick={allow}>{w.allow(picked.length)}</Button>
      </footer>
    </section>
  );
}
