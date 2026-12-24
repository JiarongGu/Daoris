import "./styles/base.css";
import "./styles/code.css";
import "./styles/diff.css";
import "./styles/review.css";
import "./styles/terminal.css";

// 读代码
export {
  CodeView, type CodeDiagnostic, type CodeHighlight, type CodeNote, type CodeViewHandle, type CodeViewProps, type LineBlame,
} from "./code/CodeView.tsx";
export { CodeBlock, CodeGroup, CodeText, PathLabel, type CodeBlockProps, type CodeGroupItem } from "./code/CodeBlock.tsx";
export { ProblemList, type Problem, type ProblemListProps } from "./code/ProblemList.tsx";
export { StackTrace, type StackTraceProps } from "./code/StackTrace.tsx";

// 看变更
export { DiffView, type Decisions, type DiffFound, type DiffViewHandle, type DiffViewProps } from "./diff/DiffView.tsx";
export { DiffFile, splitChange, type DiffFileProps } from "./diff/DiffFile.tsx";
export { DiffStat, StatusMark } from "./diff/DiffStat.tsx";
export { InlineDiff } from "./diff/InlineDiff.tsx";
export { ChangeTree, type ChangeTreeProps } from "./diff/ChangeTree.tsx";
export { ConflictView, type ConflictChoices, type ConflictViewProps } from "./diff/ConflictView.tsx";

// 审阅与评论
export { ChangeReview, type ChangeReviewProps } from "./diff/ChangeReview.tsx";
export { ReviewSubmit, type ReviewSubmission, type ReviewSubmitProps } from "./diff/ReviewSubmit.tsx";
export { ThreadCard, type ThreadCardProps } from "./diff/Thread.tsx";
export { Composer as CommentComposer, type ComposerProps as CommentComposerProps } from "./diff/Composer.tsx";
export { CommentBody, type CommentBodyProps } from "./diff/CommentBody.tsx";
export { DraftContext, useDraftStore, type DraftStore } from "./hooks/drafts.ts";

// 终端
export {
  TerminalView, useTerminalBuffer, useTerminalReading, type TerminalState, type TerminalViewHandle, type TerminalViewProps,
} from "./terminal/TerminalView.tsx";
export { CommandCard, type CommandCardProps, type CommandRun, type CommandState } from "./terminal/CommandCard.tsx";
export { CommandInput, useRecall, type CommandInputHandle, type CommandInputProps } from "./terminal/CommandInput.tsx";
export { TerminalSession, type TerminalSessionProps } from "./terminal/TerminalSession.tsx";

// 小件
export { FileLink, placeText, type OpenFile } from "./parts/links.tsx";
export { LineText, type Mark } from "./parts/line.tsx";
export type { LineAction } from "./parts/picked.tsx";
export type { MenuAction, MenuEntry } from "./parts/menu.tsx";
export { formatRanges, type LineRange } from "./core/ranges.ts";
export type { ScrollAlign } from "./hooks/virtual.ts";

// 文字
export { developerChinese, developerEnglish, DeveloperWordsProvider, type DeveloperWords } from "./words.ts";

// 不依赖界面的部分
export {
  hasLanguage, Highlighter, highlightLines, languageIds, registerLanguage, tokenizeLine,
  type Embed, type Grammar, type GrammarState, type LineState, type Rule, type RuleContext, type Token, type TokenKind,
} from "./core/highlight.ts";
export { languageName, languageOf, normalLanguage } from "./core/language.ts";
export { foldRanges, type FoldMap, type FoldRange } from "./core/folding.ts";
export { compileSearch, searchLines, type Match, type SearchQuery, type SearchResult } from "./core/search.ts";
export {
  alignSequences, applyDecisions, countChanges, countLines, diffText, diffWords, splitHunk,
  type ChangeStatus, type DiffLine, type DiffOptions, type DiffSide, type FileChange, type Hunk, type HunkDecision, type Span,
} from "./core/diff.ts";
export { formatHunk, formatPatch, parsePatch, signed } from "./core/patch.ts";
export { parseConflicts, resolveConflicts, type ConflictChoice, type ConflictPart, type ConflictSide } from "./core/conflict.ts";
export type { DiffMode } from "./core/rows.ts";
export type { DiffAnchor, ReviewAuthor, ReviewComment, ReviewHandlers, ReviewThread, ReviewVerdict } from "./core/review.ts";
export type { AnsiStyle } from "./core/ansi.ts";
export { stripAnsi, TerminalBuffer, type TerminalBufferOptions, type TerminalStream, type WriteOptions } from "./core/terminal.ts";
export { TerminalReading, type TerminalFilter, type TerminalReadingOptions } from "./core/terminal-reading.ts";
export { findLinks, severityOf, type FilePlace, type Severity, type TextLink } from "./core/paths.ts";
export { parseStack, type StackFrame, type StackSection } from "./core/trace.ts";
export { splitLines, type DeveloperSize } from "./core/text.ts";
