export type { Actor, Awaitable, Hue, Origin, OriginKind, Revision, RevisionAction, Scope, ScopeKind, TimeInput } from "./core/types.ts";
export { contextWords, useContextWords, type ContextWords } from "./core/words.tsx";
export { ScopeTag, type ScopeTagProps } from "./parts/Basics.tsx";
export { ProvenanceTrail, RevisionHistory, type ProvenanceTrailProps, type RevisionHistoryProps } from "./parts/History.tsx";

export { RailSlot, type RailArrangement, type RailSlotProps } from "./rail/Arrange.tsx";
export { ContextRail, RailFacts, RailRow, RailRows, RailSection, type ContextRailProps, type RailFact, type RailFolds, type RailRowProps, type RailRowsProps, type RailSectionProps } from "./rail/Rail.tsx";

export type { Project, ProjectConversation, ProjectRole, Repository } from "./projects/types.ts";
export { ProjectCard, ProjectHeader, ProjectLibrary, ProjectMark, type ProjectActions, type ProjectCardProps, type ProjectHeaderProps, type ProjectLibraryProps, type ProjectSort, type ProjectTab, type ProjectView } from "./projects/Library.tsx";
export { ProjectDialog, ProjectPicker, type ProjectDialogProps, type ProjectDraft, type ProjectPickerProps, type ProjectStart } from "./projects/Create.tsx";
export { ProjectConversations, type ProjectConversationsProps } from "./projects/ProjectConversations.tsx";
export { ProjectAccess, type ProjectAccessProps, type ProjectMember } from "./projects/ProjectAccess.tsx";
export { RepositoryMap, type RepositoryMapProps } from "./projects/Repositories.tsx";
export { layerRepositories, type RepositoryGraph } from "./projects/graph.ts";

export type { LayerKind } from "./instructions/words.ts";
export { InstructionEditor, type InstructionEditorProps, type InstructionIssue } from "./instructions/InstructionEditor.tsx";
export { InstructionStack, type InstructionLayer, type InstructionStackProps } from "./instructions/InstructionStack.tsx";
export { GuidanceComposer, type GuidanceComposerProps, type GuidanceDraft, type GuidanceReach } from "./instructions/GuidanceComposer.tsx";

export type { KnowledgeDetails, KnowledgeItem, KnowledgeKind, KnowledgePassage, KnowledgeStatus, KnowledgeUse } from "./knowledge/types.ts";
export { KnowledgeLibrary, type KnowledgeLibraryProps, type KnowledgeSource } from "./knowledge/KnowledgeLibrary.tsx";
export { KnowledgeCapacity, KnowledgeDetail, KnowledgeNoteDialog, KnowledgeProbe, type KnowledgeCapacityProps, type KnowledgeDetailProps, type KnowledgeNoteDialogProps, type KnowledgeProbeProps } from "./knowledge/More.tsx";

export { fullnessOf, isRead, usedTokens, type ContextEntry, type ContextPart, type ContextShare, type ContextUncounted, type ContextUsage, type EntryState, type Fullness } from "./window/types.ts";
export { ContextGauge, type ContextAside, type ContextCompaction, type ContextGaugeProps } from "./window/ContextGauge.tsx";
export { ContextBreakdown, useUsageReading, type ContextBreakdownProps, type UsageReading } from "./window/Breakdown.tsx";
export { ContextMap, type ContextMapProps } from "./window/Usage.tsx";
export { ContextInventory, type ContextInventoryProps } from "./window/ContextInventory.tsx";
export { ContextBudget, type BudgetPlan, type BudgetShare, type ContextBudgetProps } from "./window/ContextBudget.tsx";
export { CompactionMark, CompactionPanel, type CompactionFate, type CompactionItem, type CompactionMarkProps, type CompactionPanelProps, type CompactionPhase } from "./window/Compaction.tsx";
export { ContextFlow, type ContextFlowProps, type FlowEvent, type FlowPoint } from "./window/Handover.tsx";

export { isLive, type Memory, type MemoryKind, type MemoryStatus, type MemoryTrust } from "./memory/types.ts";
export { MemoryCard, MemoryLibrary, type MemoryActions, type MemoryCardProps, type MemoryLibraryProps } from "./memory/Library.tsx";
export { MemoryNotice, MemoryReview, type MemoryNoticeProps, type MemoryReviewProps, type MemorySuggestion, type SuggestionAnswer } from "./memory/Review.tsx";
export {
  MemoryControls, MemoryImpact, MemoryImportDialog, MemorySummary, MethodTrials, parseMemories, SelfRuleReview,
  type ImpactedWork, type ImpactState, type MemoryControlsProps, type MemoryImpactProps, type MemoryImportDialogProps, type MemorySettings, type MemorySummaryProps, type MemorySummarySection, type MethodTrial, type MethodTrialsProps, type SelfRule, type SelfRuleReviewProps,
} from "./memory/More.tsx";

export type { BriefItem, Claim, ConflictAnswer, Decision, DecisionStatus, Milestone, MilestoneKind, PastAnswer, RecallHit, RecallKind, StandingAnswer } from "./continuity/types.ts";
export { DecisionCard, DecisionLog, DecisionNotice, type DecisionActions, type DecisionCardProps, type DecisionLogProps, type DecisionNoticeProps } from "./continuity/Decisions.tsx";
export { StatementConflict, RepeatQuestion, StandingAnswers, type StatementConflictProps, type RepeatQuestionProps, type StandingAnswersProps } from "./continuity/Answers.tsx";
export { ContinuityBrief, ContinuityTimeline, RecallSearch, type ContinuityBriefProps, type ContinuityTimelineProps, type RecallSearchProps } from "./continuity/Recall.tsx";

export { numberSources, parseRuns, reportMarkdown, type ClaimStatus, type Report, type ReportBlock, type ReportClaim, type ReportRun, type ResearchDepth, type ResearchPhase, type ResearchSource, type ResearchStep, type SourceKind, type SourceQuote, type SourceState, type SourceTrust, type StepState } from "./research/types.ts";
export { ResearchPlanEditor, ResearchQuestions, ResearchSetup, type PlanStep, type ResearchPlace, type ResearchPlanEditorProps, type ResearchQuestion, type ResearchQuestionsProps, type ResearchRequest, type ResearchSetupProps, type ResearchSince } from "./research/Setup.tsx";
export { ResearchProgress, type ResearchProgressProps } from "./research/ResearchProgress.tsx";
export { ClaimList, ResearchSourceCard, ResearchSourceList, SourceMark, type ClaimListProps, type ResearchSourceCardProps, type ResearchSourceListProps } from "./research/Sources.tsx";
export { ResearchCitation, ResearchReport, type ResearchCitationProps, type ResearchReportProps } from "./research/Report.tsx";
