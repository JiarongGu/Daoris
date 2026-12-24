export type { Actor, Awaitable, Hue, LoadStatus, Origin, OriginKind, Revision, RevisionAction, RootProps, Scope, ScopeKind, TimeInput } from "./core/types.ts";
export { ContextWordsProvider, contextChinese, useContextWords, type ContextWords, type ContextWordsChange, type ContextWordsProviderProps } from "./core/words.tsx";
export { diffText, type DiffKind, type DiffPart } from "./core/diff.ts";
export { estimateTokens } from "./core/text.ts";
export { ScopeTag, type ScopeTagProps } from "./parts/basics.tsx";
export { ProvenanceTrail, RevisionHistory, TextDiff, type ProvenanceTrailProps, type RevisionHistoryProps, type TextDiffProps } from "./parts/history.tsx";

export { RailSlot, type RailArrangement, type RailSlotProps } from "./rail/arrange.tsx";
export { ContextRail, RailFacts, RailRow, RailRows, RailSection, type ContextRailProps, type RailFact, type RailFolds, type RailRowProps, type RailRowsProps, type RailSectionProps } from "./rail/rail.tsx";

export type { Project, ProjectConversation, ProjectRole, Repository } from "./projects/types.ts";
export { ProjectCard, ProjectHeader, ProjectLibrary, ProjectMark, type ProjectActions, type ProjectCardProps, type ProjectHeaderProps, type ProjectLibraryProps, type ProjectSort, type ProjectTab, type ProjectView } from "./projects/library.tsx";
export { ProjectDialog, ProjectPicker, type ProjectDialogProps, type ProjectDraft, type ProjectPickerProps, type ProjectStart } from "./projects/create.tsx";
export { ProjectConversations, type ProjectConversationsProps } from "./projects/conversations.tsx";
export { ProjectAccess, type ProjectAccessProps, type ProjectMember } from "./projects/access.tsx";
export { RepositoryMap, type RepositoryMapProps } from "./projects/repositories.tsx";
export { layerRepositories, type RepositoryGraph } from "./projects/graph.ts";

export type { LayerKind } from "./instructions/words.ts";
export { InstructionEditor, type InstructionEditorProps, type InstructionIssue } from "./instructions/editor.tsx";
export { InstructionStack, type InstructionLayer, type InstructionStackProps } from "./instructions/stack.tsx";
export { GuidanceComposer, type GuidanceComposerProps, type GuidanceDraft, type GuidanceReach } from "./instructions/guidance.tsx";

export type { KnowledgeDetails, KnowledgeItem, KnowledgeKind, KnowledgePassage, KnowledgeStatus, KnowledgeUse } from "./knowledge/types.ts";
export { KnowledgeLibrary, type KnowledgeLibraryProps, type KnowledgeSource } from "./knowledge/library.tsx";
export { KnowledgeCapacity, KnowledgeDetail, KnowledgeNoteDialog, KnowledgeProbe, type KnowledgeCapacityProps, type KnowledgeDetailProps, type KnowledgeNoteDialogProps, type KnowledgeProbeProps } from "./knowledge/more.tsx";

export { fullnessOf, isRead, usedTokens, type ContextEntry, type ContextPart, type ContextShare, type ContextUncounted, type ContextUsage, type EntryState, type Fullness } from "./window/types.ts";
export { contextEnglish } from "./window/english.ts";
export { ContextGauge, type ContextAside, type ContextCompaction, type ContextGaugeProps } from "./window/gauge.tsx";
export { ContextBreakdown, useUsageReading, type ContextBreakdownProps, type UsageReading } from "./window/breakdown.tsx";
export { ContextMap, type ContextMapProps } from "./window/usage.tsx";
export { ContextInventory, type ContextInventoryProps } from "./window/inventory.tsx";
export { allocateBudget, ContextBudget, type BudgetPlan, type BudgetShare, type ContextBudgetProps } from "./window/budget.tsx";
export { CompactionMark, CompactionPanel, type CompactionFate, type CompactionItem, type CompactionMarkProps, type CompactionPanelProps, type CompactionPhase } from "./window/compaction.tsx";
export { ContextFlow, HandoverPreview, type ContextFlowProps, type FlowEvent, type FlowPoint, type HandoverPreviewProps, type HandoverState, type HandoverWay } from "./window/handover.tsx";

export { isLive, type Memory, type MemoryKind, type MemoryStatus, type MemoryTrust } from "./memory/types.ts";
export { MemoryCard, MemoryLibrary, type MemoryActions, type MemoryCardProps, type MemoryLibraryProps } from "./memory/library.tsx";
export { MemoryNotice, MemoryReview, type MemoryNoticeProps, type MemoryReviewProps, type MemorySuggestion, type SuggestionAnswer } from "./memory/review.tsx";
export {
  MemoryControls, MemoryImpact, MemoryImportDialog, MemorySummary, MethodTrials, parseMemories, SelfRuleReview,
  type ImpactedWork, type ImpactState, type MemoryControlsProps, type MemoryImpactProps, type MemoryImportDialogProps, type MemorySettings, type MemorySummaryProps, type MemorySummarySection, type MethodTrial, type MethodTrialsProps, type SelfRule, type SelfRuleReviewProps,
} from "./memory/more.tsx";

export type { BriefItem, Claim, ConflictAnswer, Decision, DecisionStatus, Milestone, MilestoneKind, PastAnswer, RecallHit, RecallKind, StandingAnswer } from "./continuity/types.ts";
export { DecisionCard, DecisionLog, DecisionNotice, type DecisionActions, type DecisionCardProps, type DecisionLogProps, type DecisionNoticeProps } from "./continuity/decisions.tsx";
export { ConflictResolver, RepeatQuestion, StandingAnswers, type ConflictResolverProps, type RepeatQuestionProps, type StandingAnswersProps } from "./continuity/answers.tsx";
export { ContinuityBrief, ContinuityTimeline, RecallSearch, type ContinuityBriefProps, type ContinuityTimelineProps, type RecallSearchProps } from "./continuity/recall.tsx";

export { numberSources, parseRuns, reportMarkdown, type ClaimStatus, type Report, type ReportBlock, type ReportClaim, type ReportRun, type ResearchDepth, type ResearchPhase, type ResearchSource, type ResearchStep, type SourceKind, type SourceQuote, type SourceState, type SourceTrust, type StepState } from "./research/types.ts";
export { ResearchPlanEditor, ResearchQuestions, ResearchSetup, type PlanStep, type ResearchPlace, type ResearchPlanEditorProps, type ResearchQuestion, type ResearchQuestionsProps, type ResearchRequest, type ResearchSetupProps, type ResearchSince } from "./research/setup.tsx";
export { ResearchProgress, type ResearchProgressProps } from "./research/progress.tsx";
export { ClaimList, SourceCard, SourceList, SourceMark, type ClaimListProps, type SourceCardProps, type SourceListProps } from "./research/sources.tsx";
export { Citation, ResearchReport, type CitationProps, type ResearchReportProps } from "./research/report.tsx";
