// A question only the person can answer. While it waits it is the same request the composer shows; once settled, one line says what was answered.
import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { QuestionRequest } from "../prompt/request/RequestDock.tsx";
import { useSize } from "./core/hooks";
import { StateMark } from "./parts/StateMark";
import { MessageProse } from "./MessageProse";
import { useWords } from "./ConversationProvider";
import type { ConversationHandlers, ConversationSize, Handled, QuestionAnswer, QuestionData } from "./types";
import "./base.css";
import "./asking.css";

export interface QuestionCardProps extends RootProps {
  question: QuestionData;
  onAnswer?: (answer: QuestionAnswer) => Handled;
  onOpenLink?: ConversationHandlers["onOpenLink"];
  size?: ConversationSize;
}

export function QuestionCard({ question, onAnswer, onOpenLink, size, className, style, ref }: QuestionCardProps) {
  const words = useWords(), scale = useSize(size), say = words.question, { id, title, options, state, answer: given } = question;
  if (state === "waiting") return <div className={className} style={style} ref={ref} data-waits data-question={id}>
    <QuestionRequest questions={[question]} overComposer={false} onSubmit={onAnswer && (answers => onAnswer(answers[id]!))} renderDetail={detail => <MessageProse part="detail" text={detail} onOpenLink={onOpenLink} size={scale} />} />
  </div>;
  const said = given && [...options.filter(option => given.options.includes(option.id)).map(option => option.label), ...given.text ? [given.text] : []];
  return <div style={style} ref={ref} className={cx("du-conversation du-conversation-settled", className)} data-size={scale}><StateMark state={state === "answered" ? "done" : "stopped"} size="md" />
    <p><span>{state === "withdrawn" ? say.withdrawn : given?.delegated ? say.delegated : say.answered}</span><span data-part="title">{title}</span>{said && said.length > 0 && <b data-part="answer">{words.list(said)}</b>}</p></div>;
}
