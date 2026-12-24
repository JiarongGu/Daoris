import { CodeBlock as Block, CodeView as Reading, languageOf, normalLanguage, TerminalView } from "@daoris/ui/developer";
import { DiffView, sending, type Send } from "./diff.tsx";
import "./code.css";

export type { Send };

export interface CodeViewProps {
  text: string;
  /// The file this is. It names the reader and says which language it is in, unless `language` does.
  path?: string;
  language?: string;
  label?: string;
  /// The number of the first line, when the text begins part of the way through its file.
  first?: number;
  /// A line to open at, by its number.
  line?: number;
  /// The rest of a long text, asked for as its end or the line to open at comes near.
  more?: () => void;
  loading?: boolean;
  wrapped?: boolean;
  send?: Send;
}

/// The reader for any text with lines, as a conversation reads one too. The page adds where picked lines go and how the rest of a file arrives.
export function CodeView({ text, path, language, label, first, line, more, loading, wrapped, send }: CodeViewProps) {
  return <div className="content-reader">
    <Reading value={text} path={path} language={language} label={label} firstLine={first} line={line} size="small" defaultWrap={wrapped}
      actions={sending(send)} partial={more || loading ? { ahead: true, busy: loading, onMore: more } : undefined} />
  </div>;
}

/// A log someone kept as a file, read from its first line in the room any file has.
export function LogView({ text, label }: { text: string; label: string }) {
  return <div className="content-reader"><TerminalView text={text} label={label} lineNumbers defaultFollow={false} /></div>;
}

/// Code among other words: a fenced block in a message, a command, a schema. A patch is drawn as its changes.
export function CodeBlock({ text, language, path, label, numbers }: { text: string; language?: string; path?: string; label?: string; numbers?: boolean }) {
  if ((language ? normalLanguage(language) : languageOf(path, text)) === "diff") return <DiffView patch={text} path={path} label={label} />;
  return <Block value={text} language={language} path={path} title={label} lineNumbers={numbers} size="small" />;
}
