import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { settleScopes } from "../core/scopes.ts";
import { toTime } from "../core/time.ts";
import type { AccessScope, DeviceKind, PairAttempt, PairHandlers } from "../core/types.ts";
import { useAccessClock, useAccessWords } from "../Settings.tsx";
import { useReport, type Reporting } from "../parts/act.ts";
import { ProblemText, TimeLeft, Trouble } from "../parts/Bits.tsx";
import { usePhase } from "../parts/phase.ts";
import { QrCode } from "../parts/QrCode.tsx";
import { Button, CopyButton, Field, Icon, PinField, Segmented, Spinner, TextField, isComposing } from "../parts/shared.ts";
import { CodeDisplay } from "../signin/DeviceCode.tsx";
import { ScopePicker } from "../connectors/Scopes.tsx";
import { DeviceMark } from "./DeviceList.tsx";
import "../styles/base.css";
import "../styles/devices.css";
import "../styles/signin.css";

export interface PairingProps extends PairHandlers, Pick<RootProps, "className" | "style"> {
  attempt?: PairAttempt;
  /** 可以走哪几边。只有一边时不出现切换。 */
  sides?: readonly PairAttempt["side"][];
  /** 新设备可以做什么。在给出代码的这一边选。 */
  abilities?: readonly AccessScope[];
  /** 先替人选上的。 */
  usual?: readonly string[];
  /** 附近找到的设备，不用输代码。 */
  nearby?: readonly { id: string; name: string; kind: DeviceKind; description?: string }[];
  /** 代码有几位，默认 8。 */
  codeLength?: number;
}

/** 把另一台设备接进来。一边给代码一边输，两边核对同一组数字，确认一致再给权限。 */
export function Pairing({ attempt, sides = ["offer", "join"], abilities = [], usual = [], nearby = [], codeLength = 8, className, style, ...acts }: PairingProps) {
  const w = useAccessWords().pairing, report = useReport<PairHandlers>(acts), [picked, setPicked] = useState<PairAttempt["side"]>(sides[0] ?? "offer");
  const side = attempt?.side ?? picked, phase = attempt?.phase ?? "idle", box = usePhase(phase, phase === "idle" ? undefined : w.phases[phase as keyof typeof w.phases]);
  const body = () => {
    if (!attempt) return side === "offer" ? (
      <div className="du-identity-pair-start"><p>{w.offerDetail}</p><Button variant="solid" busy={report.busy("start")} onClick={() => report.send("onStart", ["offer"], "start")}>{w.showCode}</Button></div>
    ) : <Join report={report} nearby={nearby} length={codeLength} />;
    switch (attempt.phase) {
      case "waiting": return attempt.code ? <Offer attempt={attempt} report={report} /> : <Wait text={w.phases.waiting} />;
      case "expired": return attempt.code ? <Offer attempt={attempt} report={report} /> : <Failed attempt={attempt} report={report} />;
      case "matching": return <Match attempt={attempt} report={report} />;
      case "granting": return side === "offer" ? <Grant attempt={attempt} report={report} abilities={abilities} usual={usual} /> : <Wait text={w.waitGrant} />;
      case "failed": return <Failed attempt={attempt} report={report} />;
      case "done": return (
        <div className="du-identity-finished"><Icon name="success" size="xl" /><strong>{w.done(attempt.device?.name ?? w.device)}</strong><Button variant="solid" data-start="" busy={report.busy("finish")} onClick={() => report.send("onFinish", [attempt.id], "finish")}>{w.finish}</Button></div>
      );
      default: return <Wait text={w.phases[attempt.phase]} />;
    }
  };
  return (
    <div style={style} {...box} className={cx("du-identity du-identity-pairing", className)} data-phase={phase}>
      {sides.length > 1 && !attempt && <Segmented aria-label={w.side} value={side} options={sides.map((one) => ({ value: one, label: w.sides[one] }))} onChange={setPicked} />}
      {body()}
      {["start", "join", "match", "grant", "renew", "cancel", "finish"].map((key) => <Trouble key={key} of={report} at={key} />)}
      {attempt && phase !== "done" && phase !== "failed" && phase !== "matching" && <footer className="du-identity-acts"><Button size="sm" variant="ghost" busy={report.busy("cancel")} onClick={() => report.send("onCancel", [attempt.id], "cancel")}>{w.cancel}</Button></footer>}
    </div>
  );
}

const Wait = ({ text }: { text: string }) => <div className="du-identity-waiting" role="status"><Spinner size="sm" /><span>{text}</span></div>;

interface StageProps { attempt: PairAttempt; report: Reporting<PairHandlers> }

function Offer({ attempt, report }: StageProps) {
  const w = useAccessWords().pairing, now = useAccessClock("second"), end = toTime(attempt.expiresAt), stale = attempt.phase === "expired" || end !== undefined && end <= now;
  return (
    <div className="du-identity-offer">
      {attempt.url && <div data-stale={stale || undefined}>{stale ? <span className="du-identity-qr-gone"><Icon name="clock" size="xl" /></span> : <QrCode value={attempt.url} label={w.scanLabel} size={148} />}</div>}
      <div>
        <p>{attempt.url ? w.scanOrType : w.type}</p>
        <div className="du-identity-acts"><CodeDisplay code={attempt.code!} stale={stale} label={w.code} />{!stale && <CopyButton value={attempt.code!} label={w.copyCode} />}</div>
        <div className="du-identity-waiting" role="status">
          {stale ? <><Icon name="clock" size="md" /><span>{w.phases.expired}</span><Button size="sm" variant="solid" icon="refresh" data-start="" busy={report.busy("renew")} onClick={() => report.send("onRenew", [attempt.id], "renew")}>{w.renew}</Button></>
            : <><Spinner size="sm" /><span>{w.phases.waiting}</span>{end !== undefined && <TimeLeft to={end} say={w.left} />}</>}
        </div>
        <p className="du-identity-note">{w.neverShare}</p>
      </div>
    </div>
  );
}

function Join({ report, nearby, length }: { report: Reporting<PairHandlers>; nearby: NonNullable<PairingProps["nearby"]>; length: number }) {
  const w = useAccessWords().pairing, [code, setCode] = useState("");
  const send = (whole: string) => { if (whole.length === length) report.send("onJoin", [whole], "join"); };
  return (
    <div className="du-identity-pair-start">
      <p>{w.joinDetail}</p>
      <Field label={w.code} disabled={report.busy("join")}><PinField length={length} group={Math.ceil(length / 2)} alphabet="letters" value={code} onChange={(next: string) => { setCode(next); report.clear("join"); }} onComplete={send} /></Field>
      <Button variant="solid" busy={report.busy("join")} disabled={code.length < length} onClick={() => send(code)}>{w.join}</Button>
      {nearby.length > 0 && report.takes("onJoinNearby") && (
        <section aria-label={w.nearby}>
          <h4>{w.nearby}</h4>
          <ul className="du-identity-list">
            {nearby.map((one) => <li key={one.id}><button type="button" className="du-identity-near" disabled={report.busy("join")} onClick={() => report.send("onJoinNearby", [one.id], "join")}><DeviceMark kind={one.kind} /><span>{one.name}{one.description && <small>{one.description}</small>}</span><Icon name="chevronRight" size="md" /></button></li>)}
          </ul>
        </section>
      )}
    </div>
  );
}

/** 两边的数字一样，才说明中间没有别人。不一致时宿主应立刻中断。 */
function Match({ attempt, report }: StageProps) {
  const w = useAccessWords().pairing, { device, match = "" } = attempt, busy = report.busy("match");
  const answer = (same: boolean) => report.send("onMatch", [attempt.id, same], "match");
  return (
    <div className="du-identity-match">
      {device && <div className="du-identity-match-device"><DeviceMark kind={device.kind} size="xl" /><span><strong>{device.name}</strong><small>{[device.system, device.place].filter(Boolean).join(" · ")}</small></span></div>}
      <p>{w.sameNumber}</p>
      <CodeDisplay code={match} label={w.number} />
      <div className="du-identity-acts"><Button tone="danger" disabled={busy} onClick={() => answer(false)}>{w.different}</Button><Button variant="solid" data-start="" busy={busy} onClick={() => answer(true)}>{w.same}</Button></div>
    </div>
  );
}

function Grant({ attempt, report, abilities, usual }: StageProps & { abilities: readonly AccessScope[]; usual: readonly string[] }) {
  const w = useAccessWords().pairing, [name, setName] = useState(attempt.device?.name ?? ""), [picked, pick] = useState<readonly string[]>(() => settleScopes(abilities, usual)), busy = report.busy("grant");
  const send = () => { if (name.trim()) report.send("onGrant", [attempt.id, name.trim(), picked], "grant"); };
  return (
    <div className="du-identity-fields">
      <Field label={w.nameIt} disabled={busy}><TextField value={name} onChange={setName} onKeyDown={(event) => { if (event.key === "Enter" && !isComposing(event)) { event.preventDefault(); send(); } }} /></Field>
      {abilities.length > 0 && <div><h4>{w.may}</h4><ScopePicker scopes={abilities} value={picked} onChange={pick} disabled={busy} label={w.may} /></div>}
      <div className="du-identity-acts"><Button variant="solid" data-start="" busy={busy} disabled={!name.trim()} onClick={send}>{w.allow}</Button></div>
    </div>
  );
}

function Failed({ attempt, report }: StageProps) {
  const w = useAccessWords().pairing;
  return (
    <div className="du-identity-stopped">
      <ProblemText error={attempt.error ?? { title: w.phases[attempt.phase === "expired" ? "expired" : "failed"] }} />
      <div className="du-identity-acts"><Button variant="solid" icon="refresh" data-start="" busy={report.busy("renew")} onClick={() => report.send("onRenew", [attempt.id], "renew")}>{w.again}</Button><Button variant="ghost" onClick={() => report.send("onCancel", [attempt.id], "cancel")}>{w.cancel}</Button></div>
    </div>
  );
}
