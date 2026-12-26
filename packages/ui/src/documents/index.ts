/* 文档的结构与 Markdown 的读写，都来自 @daoris/documents */
export {
  contentOf, filed, inlineMarkdown, leafId, leavesOf, markdownText, parseInline, parseMarkdown, plainText, previewText, spoken, toMarkdown,
  type Align, type Block, type CalloutBlock, type CalloutTone, type CodeBlockData, type CustomBlock, type DocumentContent, type FigureBlock, type Footnote, type GridBlock, type GridCell,
  type HeadingBlock, type Inline, type ListBlock, type ListItem, type MarkdownOptions, type MathBlock, type ParagraphBlock, type QuoteBlock, type RuleBlock, type SpanType,
  type TableBlock, type TextLeaf, type ToggleBlock, type WritingOptions,
} from "@daoris/documents";
export {
  countWords, flattenOutline, outlineOf, referencesOf, setTask, statsOf, type DocumentStats, type OutlineItem, type Source,
} from "./core/model.ts";

/* 位置、查找与带路 */
export {
  anchorAt, anchorOf, describeRange, indexContent, indexElement, rangeOf, resolveAnchor,
  type ResolvedAnchor, type TextAnchor, type TextIndex, type TextPoint, type TextSpan,
} from "./core/anchor.ts";
export { findText, type FindMatch, type FindOptions } from "./core/find.ts";
export { reveal, type RevealOptions } from "./core/dom.ts";

/* 人、标注与修改建议 */
export { highlightTones, type Annotation, type Comment, type HighlightTone, type Moment, type Person, type Revision } from "./core/people.ts";
export {
  applyRevisions, blockLabel, compareDocuments, compareText, kindOfRevision,
  type AppliedRevisions, type ComparedBlock, type Comparison, type LeafChange, type RevisionKind, type RevisionState, type RevisionText, type TextChange,
} from "./core/revise.ts";

/* 文字 */
export { documentWords, useDocumentWords, type DocumentWords } from "./words.tsx";

/* 文章 */
export {
  Article, contentInView, headingNumbers, Markdown, placeMarks, Prose, revealAnchor, revealMark, useMarkdown,
  type ArticleLook, type ArticleProps, type Leading, type MarkdownProps, type Measure, type ProseProps, type RevisionView, type Typeface,
} from "./article/article.tsx";
export type { ArticleParts, CitationStyle } from "./article/context.ts";
export { Blocks, DocumentCode, Figure, useOpenOnSeek, type DocumentCodeProps, type FigureProps } from "./article/blocks.tsx";
export { Leaf, type LeafProps } from "./article/inline.tsx";
export { InlineMarkdown, type InlineMarkdownProps } from "./article/inline-markdown.tsx";
export { Citation, SourceCard, SourceList, type CitationProps, type SourceCardProps, type SourceListProps } from "./article/notes.tsx";

/* 目录、进度与查找 */
export { useActiveHeading, useReadingPlace, type ReadingPlace } from "./locate/follow.ts";
export { BackToTop, DocumentOutline, OutlineRail, ReadingProgress, type DocumentOutlineProps, type OutlineRailProps, type ReadingProgressProps } from "./locate/outline.tsx";
export { FindBar, FindResults, useFind, type FindBarProps, type FindResultsProps, type FindState, type FoundMatch, type UseFindOptions } from "./locate/find.tsx";

/* 选区与批注 */
export {
  HighlightSwatches, SelectionToolbar, useDraftHighlight, useTextSelection,
  type HighlightSwatchesProps, type SelectionAction, type SelectionToolbarProps, type TextSelection,
} from "./annotate/selection.tsx";
export { CommentComposer, type CommentComposerProps } from "./annotate/composer.tsx";
export {
  CommentPanel, CommentThread, MarginNotes, stackNotes,
  type CommentHandlers, type CommentPanelProps, type CommentThreadProps, type MarginNote, type MarginNotesProps, type StackedNote,
} from "./annotate/comments.tsx";

/* 校阅与对比 */
export {
  pendingRevisions, RevisionBar, RevisionCard, SuggestionComposer,
  type RevisionBarProps, type RevisionCardProps, type RevisionHandlers, type SuggestionComposerProps,
} from "./review/revisions.tsx";
export { DocumentCompare, type CompareLayout, type DocumentCompareProps } from "./review/compare.tsx";

/* 翻页与缩放 */
export { PagedArticle, type PagedArticleProps } from "./pages/paged-article.tsx";
export { PageThumbnails, PageViewer, type PageLayout, type PageRender, type PageSize, type PageThumbnailsProps, type PageViewerProps, type Rotation } from "./pages/page-viewer.tsx";
export { PageJump, stepZoom, ZoomControl, zoomSteps, type PageJumpProps, type ZoomControlProps, type ZoomLevel } from "./pages/zoom.tsx";

/* 阅读器 */
export { DocumentReader, type AnnotationDraft, type DocumentReaderProps, type SuggestionDraft } from "./reader/reader.tsx";
export { DocumentHeader, type DocumentHeaderProps } from "./reader/header.tsx";
export { defaultReading, ReadingSettings, stepText, textScales, type ReadingPreferences, type ReadingSettingsProps } from "./reader/settings.tsx";
export { DocumentNotice, DocumentSkeleton, DocumentState, type DocumentNoticeProps, type DocumentStateKind, type DocumentStateProps } from "./reader/states.tsx";
export { TextDiff, type TextDiffProps } from "./review/TextDiff.tsx";
