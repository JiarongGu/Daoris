// A question only the person can answer. While it waits it is the same request the composer shows; once settled, one line says what was answered.
import { QuestionRequest } from "../prompt/request/RequestDock.tsx";
import { useSize } from "./core/hooks";
import { StateMark } from "./parts/mark";
import { Prose } from "./prose";
import { useWords } from "./provider";
import type { ConversationHandlers, ConversationSize, Handled, QuestionAnswer, QuestionData } from "./types";
import "./base.css";
import "./asking.css";

export interface QuestionCardProps {
  question: QuestionData;
  onAnswer?: (answer: QuestionAnswer) => Handled;
  onLink?: ConversationHandlers["onLink"];
  size?: ConversationSize;
}

export function QuestionCard({ question, onAnswer, onLink, size }: QuestionCardProps) {
  const words = useWords(), scale = useSize(size), say = words.question, { id, title, options, state, answer: given } = question;
  if (state === "waiting") return <div data-waits data-question={id}>
    <QuestionRequest questions={[question]} overComposer={false} onSubmit={onAnswer && (answers => onAnswer(answers[id]!))} renderDetail={detail => <Prose part="detail" text={detail} onLink={onLink} size={scale} />} />
  </div>;
  const said = given && [...options.filter(option => given.options.includes(option.id)).map(option => option.label), ...given.text ? [given.text] : []];
  return <div className="du-conversation du-conversation-settled" data-size={scale}><StateMark state={state === "answered" ? "done" : "stopped"} size="md" />
    <p><span>{state === "withdrawn" ? say.withdrawn : given?.delegated ? say.delegated : say.answered}</span><span data-part="title">{title}</span>{said && said.length > 0 && <b data-part="answer">{words.list(said)}</b>}</p></div>;
}
