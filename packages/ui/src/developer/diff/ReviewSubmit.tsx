/** 交出审阅：结论、总评，以及一起发出去的那些攒着的评论。 */
import { Area } from "../../foundation/Input.tsx";
import { CheckInput } from "../../foundation/Check.tsx";
import { useId, useState, type KeyboardEvent } from "react";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Button } from "../../foundation/Button.tsx";
import { isComposing, type RootProps, cx } from "../../foundation/utils.ts";
import type { ReviewVerdict } from "../core/review.ts";
import { useTask } from "../hooks/basics.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/review.css";

export interface ReviewSubmission { verdict: ReviewVerdict; summary: string }

export interface ReviewSubmitProps extends RootProps<HTMLFormElement> {
  onSubmit: (review: ReviewSubmission) => unknown;
  onDone?: () => void;
  /** 攒着还没发的评论条数。 */
  drafts?: number;
  /** 还没看过的文件数，提交前提醒一句，不拦。 */
  unviewed?: number;
  /** 未解决的评论条数；选「通过」时提醒。 */
  open?: number;
  verdicts?: readonly ReviewVerdict[];
}

const ICONS: Record<ReviewVerdict, IconName> = { approve: "success", "request-changes": "undo", comment: "chat" };
const ALL: readonly ReviewVerdict[] = ["approve", "request-changes", "comment"];

export function ReviewSubmit({ onSubmit, onDone, drafts = 0, unviewed = 0, open = 0, verdicts = ALL, className, style, ref }: ReviewSubmitProps) {
  const words = useWords();
  const id = useId();
  const [verdict, setVerdict] = useState<ReviewVerdict>();
  const [summary, setSummary] = useState("");
  const { busy, error, run } = useTask();
  // 结论由人来选，不替人先选好。要人改，却一句话、一条评论都没有，对方无从下手。
  const missing = !verdict ? words.chooseVerdict : verdict !== "approve" && !summary.trim() && !drafts && !(verdict === "request-changes" && open) ? words.sayWhy : "";
  const submit = async () => {
    if (!verdict || missing || busy) return;
    if (await run(() => onSubmit({ verdict, summary: summary.trim() }))) { setSummary(""); onDone?.(); }
  };
  const press = (event: KeyboardEvent) => {
    if (event.key === "Enter" && (event.ctrlKey || event.metaKey) && !isComposing(event)) { event.preventDefault(); void submit(); }
  };
  const notes = [
    drafts > 0 && words.draftsGoToo(drafts),
    unviewed > 0 && words.unviewedLeft(unviewed),
    verdict === "approve" && open > 0 && words.openLeft(open),
  ].filter((note): note is string => !!note);
  return (
    <form style={style} ref={ref} className={cx("du-developer-submit", className)} onKeyDown={press} onSubmit={(event) => { event.preventDefault(); void submit(); }}>
      <fieldset disabled={busy}>
        <legend>{words.verdict}</legend>
        {verdicts.map((item, index) => (
          <label key={item} data-verdict={item} data-checked={item === verdict || undefined}>
            <CheckInput type="radio" name={id} value={item} checked={item === verdict} data-autofocus={index === 0 || undefined} onChange={() => setVerdict(item)} />
            <Icon name={ICONS[item]} size="md" />
            <span><strong>{words.verdicts[item]}</strong><small>{words.verdictHints[item]}</small></span>
          </label>
        ))}
      </fieldset>
      <Area size="sm" value={summary} minRows={3} readOnly={busy} placeholder={words.summaryPlaceholder} aria-label={words.summary} onChange={setSummary} />
      {notes.length > 0 && <ul>{notes.map((note) => <li key={note}>{note}</li>)}</ul>}
      {error && <p className="du-developer-composer-problem" role="alert">{words.notSent}：{error}</p>}
      <footer>
        <span>{missing}</span>
        <Button size="sm" variant="solid" type="submit" busy={busy} disabled={!!missing} shortcut="mod+enter">{words.submitReview}</Button>
      </footer>
    </form>
  );
}
