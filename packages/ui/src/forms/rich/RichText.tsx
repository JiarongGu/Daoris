import type { RootProps } from "../../foundation/utils.ts";
import { Fragment } from "react";
import type { CSSProperties, ReactNode } from "react";
import { cx } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import { isMention, numbersOf } from "./model.ts";
import type { Block, Doc, Mention, Piece } from "./model.ts";
import "../styles/base.css";
import "../styles/rich.css";

export interface RichTextProps extends RootProps {
  value: Doc;
  /** 点了一个提及；不给就只是文字 */
  onMention?: (mention: Mention) => void;
  /** 只读内容里的待办也能勾；不给就不能动 */
  onToggle?: (block: Block, index: number) => void;
}

function drawPiece(piece: Piece, key: number, onMention?: (mention: Mention) => void): ReactNode {
  if (isMention(piece)) {
    const text = `@${piece.mention.label}`;
    return onMention
      ? <button key={key} type="button" className="du-forms-mention" data-atom={piece.mention.kind} onClick={() => onMention(piece.mention)}>{text}</button>
      : <span key={key} className="du-forms-mention" data-atom={piece.mention.kind}>{text}</span>;
  }
  const { text, marks = [], link } = piece;
  if (!marks.length && !link) return <Fragment key={key}>{text}</Fragment>;
  let node: ReactNode = text;
  if (marks.includes("code")) node = <code className="du-forms-run is-code">{node}</code>;
  if (marks.includes("strike")) node = <s>{node}</s>;
  if (marks.includes("underline")) node = <u>{node}</u>;
  if (marks.includes("italic")) node = <em>{node}</em>;
  if (marks.includes("bold")) node = <strong>{node}</strong>;
  return link
    ? <a key={key} href={link} target="_blank" rel="noreferrer noopener" className="du-forms-run is-link">{node}</a>
    : <Fragment key={key}>{node}</Fragment>;
}

/** 把编辑器的内容原样显示出来，样子与编辑时一致。 */
export function RichText({ value, onMention, onToggle, className, style, ref }: RichTextProps) {
  const words = useWords();
  const numbers = numbersOf(value);
  return (
    <div style={style} ref={ref} className={cx("du-forms-prose", className)}>
      {value.map((block, at) => {
        const shared = {
          className: cx("du-forms-block", block.done && "is-done"),
          "data-type": block.type,
          "data-number": numbers[at] ? `${numbers[at]}.` : undefined,
          style: { "--du-forms-indent": block.indent ?? 0 } as CSSProperties,
        };
        if (block.type === "divider") return <hr key={block.id} className="du-forms-rule" />;
        if (block.type === "picture") {
          return (
            <figure key={block.id} {...shared}>
              <img src={block.src} alt={block.alt ?? ""} />
              {block.alt ? <figcaption className="du-forms-picture-note">{block.alt}</figcaption> : null}
            </figure>
          );
        }
        const body = block.pieces.map((piece, key) => drawPiece(piece, key, onMention));
        const text = <div className="du-forms-block-text">{body.length ? body : <br />}</div>;
        if (block.type === "heading1") return <h3 key={block.id} {...shared}>{text}</h3>;
        if (block.type === "heading2") return <h4 key={block.id} {...shared}>{text}</h4>;
        if (block.type === "heading3") return <h5 key={block.id} {...shared}>{text}</h5>;
        if (block.type === "quote") return <blockquote key={block.id} {...shared}>{text}</blockquote>;
        if (block.type === "code") {
          return (
            <pre key={block.id} {...shared}>
              <code className="du-forms-block-text du-forms-scroll">{body}</code>
              {block.language ? <span className="du-forms-language">{block.language}</span> : null}
            </pre>
          );
        }
        return (
          <div key={block.id} {...shared}>
            {text}
            {block.type === "todo" ? (
              <button
                type="button"
                className="du-foundation-check du-forms-todo" data-state={block.done ? "on" : "off"}
                aria-pressed={Boolean(block.done)}
                aria-label={block.done ? words.markUndone : words.markDone}
                disabled={!onToggle}
                onClick={() => onToggle?.(block, at)}
              />
            ) : null}
          </div>
        );
      })}
    </div>
  );
}
