import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import type { PromptToken } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/editor.css";

const icons: Record<string, IconName> = {
  file: "file", folder: "folder", image: "image", person: "person", people: "people", agent: "agent", conversation: "chat", document: "fileText", branch: "branch",
  commit: "commit", command: "bolt", skill: "sparkle", web: "globe", link: "link", terminal: "terminal", problem: "warning", task: "checklist", project: "box", symbol: "code", selection: "quote", memory: "book",
};

export const tokenIcon = (token: Pick<PromptToken, "kind" | "icon">): IconName | undefined => token.icon ?? icons[token.kind];

/** 一枚标记。编辑器里、已发出的消息里、队列里长得一样。 */
export function TokenChip({ token, plain, className, style, ref }: { token: PromptToken; plain?: boolean } & RootProps<HTMLSpanElement>) {
  const words = usePromptWords();
  const icon = tokenIcon(token);
  return (
    <span style={style} ref={ref} className={cx("du-prompt-token", className)} data-kind={token.kind} data-missing={token.missing ? "" : undefined} data-plain={plain || undefined}
      title={token.missing ?? token.description ?? token.text}>
      {token.missing ? <Icon name="alert" size="sm" /> : icon ? <Icon name={icon} size="sm" /> : null}
      <span className="du-prompt-token-label">{token.label}</span>
      {token.missing && <span className="du-foundation-hidden">（{words.editor.missing}）</span>}
    </span>
  );
}
