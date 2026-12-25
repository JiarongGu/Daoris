import { useEffect, useId, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import type { Awaitable, Person, TimeInput, Tone } from "./types.ts";
import { PersonLine } from "./People.tsx";
import { useAction, useAutoGrow, useNow } from "./internal/hooks.ts";
import { isComposing } from "./internal/util.ts";
import { dueInfo, fullTime, relativeTime } from "./internal/time.ts";
import { Notice } from "./internal/Feedback.tsx";
import "./styles/base.css";
import "./styles/review.css";

export type HandoffState = "draft" | "offered" | "accepted" | "returned" | "withdrawn";

export interface HandoffMaterial {
  id: string;
  name: string;
  hint?: string;
}

export interface HandoffProps {
  title: string;
  from: Person;
  /** 不给表示还没定交给谁。 */
  to?: Person;
  state: HandoffState;
  summary?: ReactNode;
  done?: readonly string[];
  remaining?: readonly string[];
  /** 接手前一定要知道的事。接收人需逐条确认后才能接手。 */
  cautions?: readonly string[];
  materials?: readonly HandoffMaterial[];
  onOpenMaterial?: (id: string) => void;
  at?: TimeInput;
  due?: TimeInput;
  /** 退回的理由，或接手时的留言。 */
  response?: string;
  currentUserId?: string;
  onSend?: () => Awaitable<unknown>;
  onWithdraw?: () => Awaitable<unknown>;
  onAccept?: () => Awaitable<unknown>;
  onReturn?: (reason: string) => Awaitable<unknown>;
  now?: TimeInput;
}

const STATE: Record<HandoffState, { label: string; tone: Tone }> = {
  draft: { label: "还没交出", tone: "neutral" },
  offered: { label: "等待接手", tone: "info" },
  accepted: { label: "已接手", tone: "success" },
  returned: { label: "已退回", tone: "warning" },
  withdrawn: { label: "已撤回", tone: "neutral" },
};
const NONE: readonly string[] = [];

/** 把一件事从一个人手里交到另一个人手里：做到哪了、还剩什么、要当心什么。 */
export function Handoff({
  title, from, to, state, summary, done = NONE, remaining = NONE, cautions = NONE, materials = [], onOpenMaterial, at, due, response,
  currentUserId, onSend, onWithdraw, onAccept, onReturn, now,
}: HandoffProps) {
  const id = useId();
  const time = useNow(now);
  const reasonBox = useRef<HTMLTextAreaElement>(null);
  const [seen, setSeen] = useState<readonly string[]>([]);
  const [returning, setReturning] = useState(false);
  const [reason, setReason] = useState("");
  const action = useAction();
  useAutoGrow(reasonBox, reason);
  useEffect(() => {
    if (returning) reasonBox.current?.focus();
  }, [returning]);

  const giver = currentUserId === from.id;
  const receiver = to !== undefined && currentUserId === to.id;
  const answering = state === "offered" && receiver;
  const unread = answering ? cautions.filter((item) => !seen.includes(item)).length : 0;
  const dueText = due === undefined ? null : dueInfo(due, time);
  const giveBack = async () => {
    const text = reason.trim();
    if (!text || !onReturn) return;
    if (await action.run("return", () => onReturn(text))) {
      setReturning(false);
      setReason("");
    }
  };

  return (
    <section className="du-workspace-root du-workspace-panel du-workspace-handoff" aria-labelledby={`${id}-title`}>
      <header className="du-workspace-review-head">
        <h3 id={`${id}-title`}>{title}</h3>
        <Badge tone={STATE[state].tone} role="status">{STATE[state].label}</Badge>
      </header>
      <div className="du-workspace-handoff-people">
        <PersonLine person={from} tag={giver ? "你" : undefined} />
        <Icon name="arrowRight" label="交给" />
        {to ? <PersonLine person={to} tag={receiver ? "你" : undefined} /> : <span className="du-workspace-placeholder">还没定交给谁</span>}
      </div>
      {(at !== undefined || (dueText && state === "offered")) && (
        <div className="du-workspace-facts">
          {at !== undefined && <span title={fullTime(at)}>{relativeTime(at, time)}</span>}
          {dueText && due !== undefined && state === "offered" && <span data-due={dueText.state} title={fullTime(due)}>希望 {dueText.label} 前接手</span>}
        </div>
      )}
      {summary && <div className="du-workspace-handoff-summary">{summary}</div>}
      {response && <p className="du-workspace-outcome" data-tone={state === "returned" ? "warning" : "success"}>{response}</p>}
      <div className="du-workspace-handoff-parts">
        {done.length > 0 && (
          <div>
            <h4>已经做完</h4>
            <ul>{done.map((item) => <li key={item}><Icon name="check" size="sm" />{item}</li>)}</ul>
          </div>
        )}
        {remaining.length > 0 && (
          <div>
            <h4>还剩下</h4>
            <ul>{remaining.map((item) => <li key={item}><Icon name="circle" size="sm" />{item}</li>)}</ul>
          </div>
        )}
      </div>
      {cautions.length > 0 && (
        <div className="du-workspace-cautions">
          <h4><Icon name="warning" size="sm" />{answering ? "接手前请逐条确认" : "需要当心"}</h4>
          <ul>
            {cautions.map((item) => (
              <li key={item}>
                {answering ? (
                  <label>
                    <span className="du-workspace-check">
                      <input type="checkbox" checked={seen.includes(item)} onChange={(event) => setSeen(event.target.checked ? [...seen, item] : seen.filter((entry) => entry !== item))} />
                      <Icon name="check" size="xs" />
                    </span>
                    <span>{item}</span>
                  </label>
                ) : <span>{item}</span>}
              </li>
            ))}
          </ul>
        </div>
      )}
      {materials.length > 0 && (
        <ul className="du-workspace-materials" aria-label="随附材料">
          {materials.map((item) => {
            const body = <><Icon name="attach" size="sm" /><span className="du-workspace-clip">{item.name}</span>{item.hint && <small>{item.hint}</small>}</>;
            return <li key={item.id}>{onOpenMaterial ? <button type="button" onClick={() => onOpenMaterial(item.id)}>{body}</button> : <span>{body}</span>}</li>;
          })}
        </ul>
      )}
      {action.error && <Notice onDismiss={action.clear}>{action.error}</Notice>}
      {answering && returning && (
        <div className="du-workspace-decide">
          <label className="du-workspace-field">
            <span>还缺什么</span>
            <textarea
              ref={reasonBox}
              className="du-workspace-input"
              rows={2}
              value={reason}
              readOnly={action.pending !== null}
              placeholder="写明需要补上的内容，对方会直接看到"
              onChange={(event) => setReason(event.target.value)}
              onKeyDown={(event) => {
                if (isComposing(event)) return;
                if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) {
                  event.preventDefault();
                  void giveBack();
                }
              }}
            />
          </label>
          <div className="du-workspace-row du-workspace-end">
            <Button size="md" variant="ghost" onClick={() => setReturning(false)}>取消</Button>
            <Button size="md" variant="solid" busy={action.pending === "return"} disabled={!reason.trim()} onClick={() => void giveBack()}>退回补充</Button>
          </div>
        </div>
      )}
      {answering && !returning && (onAccept || onReturn) && (
        <div className="du-workspace-row du-workspace-end">
          {unread > 0 && <span className="du-workspace-hint" role="status">还有 {unread} 条没确认</span>}
          {onReturn && <Button size="md" variant="ghost" onClick={() => setReturning(true)}>退回补充</Button>}
          {onAccept && <Button size="md" variant="solid" busy={action.pending === "accept"} disabled={unread > 0} onClick={() => void action.run("accept", onAccept)}>接手</Button>}
        </div>
      )}
      {giver && (state === "draft" || state === "returned" || state === "withdrawn") && onSend && (
        <div className="du-workspace-row du-workspace-end">
          <Button size="md" variant="solid" busy={action.pending === "send"} disabled={!to} onClick={() => void action.run("send", onSend)} disabledReason={to ? undefined : "先选定交给谁"}>{state === "draft" ? "交出" : "重新交出"}</Button>
        </div>
      )}
      {giver && state === "offered" && onWithdraw && (
        <div className="du-workspace-row du-workspace-end">
          <Button size="md" variant="ghost" busy={action.pending === "withdraw"} onClick={() => void action.run("withdraw", onWithdraw)}>撤回</Button>
        </div>
      )}
    </section>
  );
}
