import { Input } from "../foundation/input.tsx";
import { useEffect, useId, useRef, useState } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import type { Awaitable, Person, TimeInput } from "./types.ts";
import type { PollOption } from "./pollModel.ts";
import { tallyPoll } from "./pollModel.ts";
import { AvatarStack } from "./People.tsx";
import { useAction, useNow } from "./internal/hooks.ts";
import { isComposing } from "./internal/util.ts";
import { fullTime, relativeTime, toTime } from "./internal/time.ts";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/lists.css";

export interface PollProps {
  question: string;
  description?: string;
  options: readonly PollOption[];
  mode?: "single" | "multiple";
  maxChoices?: number;
  /** 我已经投给了谁；空数组表示还没投。票数由外面更新，组件不自行加一。 */
  value: readonly string[];
  onVote?: (ids: string[]) => Awaitable<unknown>;
  author?: Person;
  anonymous?: boolean;
  /** 什么时候能看到票数。默认投完可见，免得先看结果再跟票。 */
  reveal?: "always" | "after-vote" | "after-close";
  closesAt?: TimeInput;
  closed?: boolean;
  onClose?: () => Awaitable<unknown>;
  /** 投过票的人数，匿名多选时需要。 */
  voterCount?: number;
  /** 应投人数。 */
  eligible?: number;
  /** 至少几人投票才算数。 */
  quorum?: number;
  onAddOption?: (text: string) => Awaitable<unknown>;
  loading?: boolean;
  now?: TimeInput;
}

export function Poll({
  question, description, options, mode = "single", maxChoices, value, onVote, author, anonymous = false, reveal = "after-vote",
  closesAt, closed = false, onClose, voterCount, eligible, quorum, onAddOption, loading = false, now,
}: PollProps) {
  const id = useId();
  const at = useNow(now);
  const root = useRef<HTMLElement>(null);
  const refocus = useRef(false);
  const [changing, setChanging] = useState(false);
  const [draft, setDraft] = useState<readonly string[]>(value);
  const [adding, setAdding] = useState(false);
  const [text, setText] = useState("");
  const [asking, setAsking] = useState(false);
  const action = useAction();

  const over = closed || (closesAt !== undefined && toTime(closesAt) <= at);
  const voted = value.length > 0;
  const choosing = !over && onVote !== undefined && (!voted || changing);
  const open = reveal === "always" || over || (reveal === "after-vote" && voted);
  const tally = tallyPoll(options, mode, voterCount);
  const picked = choosing ? draft.filter((item) => options.some((option) => option.id === item)) : value;
  const full = mode === "multiple" && maxChoices !== undefined && picked.length >= maxChoices;
  const valid = quorum === undefined || tally.voters >= quorum;
  const same = picked.length === value.length && picked.every((item) => value.includes(item));

  useEffect(() => {
    if (!refocus.current) return;
    refocus.current = false;
    // 合写成一个选择器会按文档顺序取第一个，所以逐个找
    const find = (selector: string) => root.current?.querySelector<HTMLElement>(selector);
    (find("[data-poll-focus]") ?? find("fieldset input:checked") ?? find("fieldset input"))?.focus();
  }, [choosing]);

  const toggle = (option: string) => {
    if (mode === "single") setDraft([option]);
    else setDraft(picked.includes(option) ? picked.filter((item) => item !== option) : [...picked, option]);
  };
  const submit = async () => {
    if (!onVote || picked.length === 0) return;
    // 外面可能在 onVote 里就更新了 value，那时投票按钮已经消失，所以先记下要接住焦点
    refocus.current = true;
    if (await action.run("vote", () => onVote([...picked]))) setChanging(false);
    else refocus.current = false;
  };
  const addOption = async () => {
    const next = text.trim();
    if (!next || !onAddOption) return;
    if (await action.run("add", () => onAddOption(next))) {
      setText("");
      setAdding(false);
    }
  };

  const outcome = !over ? null
    : tally.votes === 0 ? "没有人投票"
    : !valid ? `只有 ${tally.voters} 人投票，没达到 ${quorum} 人，结果不作数`
    : tally.leaders.length > 1 ? `平票：${tally.leaders.map((option) => option.text).join("、")}`
    : `选定：${tally.leaders[0]?.text ?? ""}`;

  if (loading) {
    return <section className="du-workspace-root du-workspace-panel du-workspace-poll"><SkeletonRows rows={4} label="正在载入投票" /></section>;
  }

  return (
    <section ref={root} className="du-workspace-root du-workspace-panel du-workspace-poll" aria-labelledby={`${id}-question`} data-over={over || undefined}>
      <header className="du-workspace-poll-head">
        <h3 id={`${id}-question`}>{question}</h3>
        {description && <p>{description}</p>}
        <div className="du-workspace-facts">
          {author && <span>{author.name}发起</span>}
          <span>{mode === "single" ? "单选" : maxChoices ? `最多选 ${maxChoices} 项` : "可多选"}</span>
          {anonymous && <span><Icon name="eyeOff" size="sm" />匿名</span>}
          {over ? <span data-strong="">已结束</span> : closesAt !== undefined && <span title={fullTime(closesAt)}>{relativeTime(closesAt, at)}结束</span>}
        </div>
      </header>
      {outcome && <p className="du-workspace-outcome" data-tone={valid && tally.leaders.length === 1 ? "success" : "warning"}>{outcome}</p>}
      <fieldset className="du-workspace-poll-options" disabled={action.pending === "vote"}>
        <legend className="du-foundation-hidden">{question}</legend>
        {tally.results.map(({ option, votes, share, leading }) => {
          const mine = picked.includes(option.id);
          const percent = Math.round(share * 100);
          const blocked = choosing && full && !mine;
          const inner = (
            <>
              {open && <span className="du-workspace-poll-bar" style={{ inlineSize: `${share * 100}%` }} aria-hidden="true" />}
              {choosing ? (
                <input
                  type={mode === "single" ? "radio" : "checkbox"}
                  name={`${id}-choice`}
                  checked={mine}
                  disabled={blocked}
                  onChange={() => toggle(option.id)}
                />
              ) : <span className="du-workspace-poll-mine">{mine && <Icon name="check" size="sm" />}</span>}
              <span className="du-workspace-poll-text">
                <span>{option.text}{mine && !choosing && <span className="du-foundation-hidden">（我投的）</span>}</span>
                {option.note && <small>{option.note}</small>}
              </span>
              {open && !anonymous && option.voters && option.voters.length > 0 && !choosing && <AvatarStack people={option.voters} max={3} size="xs" label="投票人" />}
              {open && <span className="du-workspace-poll-votes"><b>{percent}%</b><span>{votes} 票</span></span>}
            </>
          );
          const shared = { className: "du-workspace-poll-option", "data-mine": mine || undefined, "data-leading": (over && leading && valid) || undefined };
          return choosing
            ? <label key={option.id} {...shared} data-choosing="" title={blocked ? `最多选 ${maxChoices} 项` : undefined}>{inner}</label>
            : <div key={option.id} {...shared}>{inner}</div>;
        })}
        {options.length === 0 && <p className="du-workspace-hint">还没有选项。</p>}
      </fieldset>
      {!over && onAddOption && (adding ? (
        <div className="du-workspace-row">
          <Input
            autoFocus
            value={text}
            aria-label="新选项"
            placeholder="写一个新选项"
            readOnly={action.pending === "add"}
            onChange={setText}
            onKeyDown={(event) => {
              if (isComposing(event)) return;
              if (event.key === "Enter") {
                event.preventDefault();
                void addOption();
              } else if (event.key === "Escape") {
                event.stopPropagation();
                setAdding(false);
              }
            }}
          />
          <Button size="sm" busy={action.pending === "add"} disabled={!text.trim()} onClick={() => void addOption()}>加上</Button>
          <Button size="sm" variant="ghost" onClick={() => setAdding(false)}>取消</Button>
        </div>
      ) : <Button size="sm" variant="ghost" icon="plus" className="du-workspace-start" onClick={() => setAdding(true)}>加一个选项</Button>)}
      {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
      <footer className="du-workspace-poll-foot">
        <span className="du-workspace-hint" role="status">
          {open || reveal !== "after-close"
            ? `${tally.voters}${eligible !== undefined ? `/${eligible}` : ""} 人已投${quorum !== undefined && !over && !valid ? `，还差 ${quorum - tally.voters} 人才算数` : ""}`
            : "结束后公布结果"}
          {mode === "multiple" && open && "。可多选，合计会超过 100%"}
        </span>
        {asking && !over ? (
          <span className="du-workspace-row du-workspace-push" role="group" aria-label="确认结束投票">
            <span className="du-workspace-hint">结束后不能再投</span>
            <Button size="sm" variant="ghost" onClick={() => setAsking(false)}>先不</Button>
            <Button size="sm" variant="solid" tone="danger" busy={action.pending === "close"} onClick={() => void action.run("close", () => onClose?.()).then((ok) => ok && setAsking(false))}>结束投票</Button>
          </span>
        ) : (
          <span className="du-workspace-row du-workspace-push">
            {!over && onClose && <Button size="sm" variant="ghost" onClick={() => setAsking(true)}>结束投票</Button>}
            {choosing && voted && <Button size="sm" variant="ghost" onClick={() => { refocus.current = true; setChanging(false); }}>不改了</Button>}
            {choosing && <Button size="sm" variant="solid" busy={action.pending === "vote"} disabled={picked.length === 0 || (voted && same)} onClick={() => void submit()}>{voted ? "改票" : "投票"}</Button>}
            {!choosing && !over && onVote && (
              <Button size="sm" data-poll-focus="" onClick={() => { refocus.current = true; setDraft(value); setChanging(true); }}>改投</Button>
            )}
          </span>
        )}
      </footer>
    </section>
  );
}
