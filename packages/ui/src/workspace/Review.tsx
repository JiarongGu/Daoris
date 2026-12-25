import { Area } from "../foundation/input.tsx";
import { CheckInput } from "../foundation/check.tsx";
import { useEffect, useId, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Badge } from "../foundation/status.tsx";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import type { Awaitable, TimeInput, Tone } from "./types.ts";
import type { Reviewer, ReviewPolicy, ReviewSummary, Verdict } from "./reviewModel.ts";
import { summarizeReview } from "./reviewModel.ts";
import { PersonLine } from "./People.tsx";
import { useAction, useAutoGrow, useNow } from "./internal/hooks.ts";
import { dueInfo, fullTime, relativeTime } from "./internal/time.ts";
import "./styles/base.css";
import "./styles/review.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/people.css";

export interface VerdictText {
  label: string;
  hint?: string;
}

export interface ReviewRound {
  id: string;
  title: string;
  at: TimeInput;
  reviewers: readonly Reviewer[];
}

export interface ReviewProps {
  title: string;
  /** 要审的是什么：摘要、版本、链接，任意内容。 */
  children?: ReactNode;
  reviewers: readonly Reviewer[];
  policy?: ReviewPolicy;
  currentUserId?: string;
  /** 不给则只看不能表态。 */
  onDecide?: (decision: { verdict: Verdict; comment: string }) => Awaitable<unknown>;
  onRemind?: (personId: string) => Awaitable<unknown>;
  /** 可用的选项，默认四种都有。 */
  verdicts?: readonly Verdict[];
  /** 替换选项文字，例如把「通过」改成「同意签发」。 */
  wording?: Partial<Record<Verdict, VerdictText>>;
  /** 必须写理由的选项。 */
  requireComment?: readonly Verdict[];
  due?: TimeInput;
  /** 审核已关闭，不能再改。 */
  closed?: boolean;
  /** 以前几轮。 */
  history?: readonly ReviewRound[];
  loading?: boolean;
  now?: TimeInput;
}

const WORDING: Record<Verdict, VerdictText> = {
  approve: { label: "通过", hint: "可以照此进行" },
  changes: { label: "要求修改", hint: "改好后再看一次" },
  reject: { label: "否决", hint: "不应该这样做" },
  abstain: { label: "弃权", hint: "不适合由我判断" },
};
const TONE: Record<Verdict, Tone> = { approve: "success", changes: "warning", reject: "danger", abstain: "neutral" };
const DEFAULT_VERDICTS: readonly Verdict[] = ["approve", "changes", "reject", "abstain"];
const DEFAULT_REQUIRED: readonly Verdict[] = ["changes", "reject"];
const STATE: Record<ReviewSummary["state"], { label: string; tone: Tone }> = {
  waiting: { label: "等待审核", tone: "info" },
  approved: { label: "已通过", tone: "success" },
  changes: { label: "需要修改", tone: "warning" },
  rejected: { label: "已否决", tone: "danger" },
  unreachable: { label: "无法完成", tone: "danger" },
};

function VerdictIcon({ verdict }: { verdict: Verdict | undefined }) {
  if (verdict === "approve") return <Icon name="success" />;
  if (verdict === "changes") return <Icon name="warning" />;
  if (verdict === "reject") return <Icon name="failure" />;
  if (verdict === "abstain") return <Icon name="circleMinus" />;
  return <Icon name="circle" />;
}

/** 审核结论的徽标，可以单独放在列表里。 */
export function ReviewBadge({ reviewers, policy }: { reviewers: readonly Reviewer[]; policy?: ReviewPolicy }) {
  const summary = summarizeReview(reviewers, policy);
  const { label, tone } = STATE[summary.state];
  return <Badge tone={tone} title={summary.reason}>{label}</Badge>;
}

export function Review({
  title, children, reviewers, policy, currentUserId, onDecide, onRemind, verdicts = DEFAULT_VERDICTS, wording, requireComment = DEFAULT_REQUIRED,
  due, closed = false, history = [], loading = false, now,
}: ReviewProps) {
  const id = useId();
  const at = useNow(now);
  const area = useRef<HTMLTextAreaElement>(null);
  const change = useRef<HTMLButtonElement>(null);
  const refocus = useRef(false);
  const [changing, setChanging] = useState(false);
  const [verdict, setVerdict] = useState<Verdict | null>(null);
  const [comment, setComment] = useState("");
  const [missing, setMissing] = useState(false);
  const [reminded, setReminded] = useState<readonly string[]>([]);
  const action = useAction();
  const remind = useAction();

  const words = (item: Verdict): VerdictText => wording?.[item] ?? WORDING[item];
  const summary = summarizeReview(reviewers, policy);
  const state = STATE[summary.state];
  const mine = reviewers.find((reviewer) => reviewer.person.id === currentUserId);
  const decided = mine?.verdict !== undefined && !mine.stale;
  const deciding = mine !== undefined && onDecide !== undefined && !closed && (!decided || changing);
  const mustExplain = verdict !== null && requireComment.includes(verdict);
  const dueText = due === undefined ? null : dueInfo(due, at);
  const open = summary.state === "waiting" && !closed;

  useAutoGrow(area, comment);
  useEffect(() => {
    if (deciding || !refocus.current) return;
    refocus.current = false;
    change.current?.focus();
  }, [deciding]);

  const submit = async () => {
    if (!verdict || !onDecide) return;
    if (mustExplain && !comment.trim()) {
      setMissing(true);
      area.current?.focus();
      return;
    }
    refocus.current = true;
    if (await action.run("decide", () => onDecide({ verdict, comment: comment.trim() }))) {
      setChanging(false);
      setVerdict(null);
      setComment("");
    } else refocus.current = false;
  };

  if (loading) return <section className="du-workspace-root du-workspace-panel"><SkeletonRows rows={5} label="正在载入审核" /></section>;

  return (
    <section className="du-workspace-root du-workspace-panel du-workspace-review" aria-labelledby={`${id}-title`}>
      <header className="du-workspace-review-head">
        <h3 id={`${id}-title`}>{title}</h3>
        <Badge tone={closed && summary.state === "waiting" ? "neutral" : state.tone}>{closed && summary.state === "waiting" ? "已关闭" : state.label}</Badge>
      </header>
      <div className="du-workspace-facts" role="status">
        <span>{summary.reason}</span>
        <span>{summary.approvals}/{summary.needed} 人通过</span>
        {dueText && due !== undefined && open && <span data-due={dueText.state} title={fullTime(due)}>截止 {dueText.label}</span>}
      </div>
      {children && <div className="du-workspace-review-subject">{children}</div>}
      <ul className="du-workspace-list du-workspace-reviewers" aria-label="审核人">
        {reviewers.map((reviewer) => {
          const { person, verdict: given, stale, required } = reviewer;
          const sent = reminded.includes(person.id);
          return (
            <li key={person.id} data-stale={stale || undefined}>
              <div className="du-workspace-reviewer">
                <PersonLine person={person} size="sm" tag={person.id === currentUserId ? "你" : undefined} note={[person.role, required && "必须表态"].filter(Boolean).join("，") || undefined} />
                <span className="du-workspace-verdict" data-tone={given && !stale ? TONE[given] : "neutral"}>
                  <VerdictIcon verdict={given} />
                  <span>{given ? words(given).label : "等待中"}{stale && "（内容已改，需要重看）"}</span>
                  {reviewer.at !== undefined && <time title={fullTime(reviewer.at)}>{relativeTime(reviewer.at, at)}</time>}
                </span>
                {onRemind && open && (!given || stale) && person.id !== currentUserId && (
                  <IconButton size="sm" icon={sent ? "success" : "bell"} label={sent ? `已提醒${person.name}` : `提醒${person.name}`} disabled={sent || remind.pending !== null} onClick={() => void remind.run(person.id, () => onRemind(person.id)).then((ok) => ok && setReminded((list) => [...list, person.id]))} />
                )}
              </div>
              {reviewer.comment && <p className="du-workspace-review-comment">{reviewer.comment}</p>}
            </li>
          );
        })}
      </ul>
      {remind.error && <Callout size="sm" tone="danger" live onDismiss={remind.clear}>{remind.error}</Callout>}
      {deciding && (
        <form
          className="du-workspace-decide"
          onSubmit={(event) => {
            event.preventDefault();
            void submit();
          }}
        >
          <fieldset disabled={action.pending !== null}>
            <legend>{mine?.stale ? "内容改过了，请重新表态" : "你的决定"}</legend>
            <div className="du-workspace-verdicts">
              {verdicts.map((item) => (
                <label key={item} data-tone={TONE[item]} data-checked={verdict === item || undefined}>
                  <CheckInput type="radio" name={`${id}-verdict`} checked={verdict === item} onChange={() => { setVerdict(item); setMissing(false); }} />
                  <VerdictIcon verdict={item} />
                  <span>{words(item).label}{words(item).hint && <small>{words(item).hint}</small>}</span>
                </label>
              ))}
            </div>
          </fieldset>
          <label className="du-workspace-field">
            <span>{mustExplain ? "理由（必填）" : "补充说明（可选）"}</span>
            <Area
              ref={area}
              minRows={2}
              value={comment}
              readOnly={action.pending !== null}
              aria-invalid={missing || undefined}
              aria-describedby={missing ? `${id}-missing` : undefined}
              placeholder={verdict === "changes" ? "说清要改哪里、改成什么样" : verdict === "reject" ? "说清为什么不行" : ""}
              onChange={(next) => {
                setComment(next);
                setMissing(false);
              }}
              onKeyDown={(event) => {
                if (event.key !== "Enter" || !(event.ctrlKey || event.metaKey)) return;
                event.preventDefault();
                void submit();
              }}
            />
          </label>
          {missing && verdict && <p id={`${id}-missing`} className="du-workspace-field-error" role="alert">选择「{words(verdict).label}」时，请写明理由。</p>}
          {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
          <div className="du-workspace-row du-workspace-end">
            {changing && <Button size="md" variant="ghost" onClick={() => { refocus.current = true; setChanging(false); }}>不改了</Button>}
            <Button size="md" variant="solid" type="submit" busy={action.pending !== null} disabled={verdict === null}>{verdict ? `提交「${words(verdict).label}」` : "提交决定"}</Button>
          </div>
        </form>
      )}
      {decided && !changing && onDecide && !closed && mine?.verdict && (
        <div className="du-workspace-row">
          <span className="du-workspace-hint">你的决定是「{words(mine.verdict).label}」。</span>
          <Button size="sm" variant="ghost" icon="edit" ref={change} onClick={() => {
              setVerdict(mine.verdict ?? null);
              setComment(mine.comment ?? "");
              setMissing(false);
              setChanging(true);
            }}>
            修改决定
          </Button>
        </div>
      )}
      {history.length > 0 && (
        <details className="du-workspace-history">
          <summary><Icon name="chevronRight" size="sm" />以前 {history.length} 轮</summary>
          <ol>
            {history.map((round) => (
              <li key={round.id}>
                <p><b>{round.title}</b><time title={fullTime(round.at)}>{relativeTime(round.at, at)}</time></p>
                <ul>
                  {round.reviewers.map((reviewer) => (
                    <li key={reviewer.person.id}>
                      {reviewer.person.name}：{reviewer.verdict ? words(reviewer.verdict).label : "没有表态"}{reviewer.comment && `，${reviewer.comment}`}
                    </li>
                  ))}
                </ul>
              </li>
            ))}
          </ol>
        </details>
      )}
    </section>
  );
}
