export type { MenuEntry as ConversationMenuEntry } from "../navigation/overlay/Menu.tsx";
// The conversation: its flow and everything that can stand in it, the list of conversations, and work that passes between agents.
export { ConversationProvider, useConversationSettings, type ConversationProviderProps, type ConversationSettings, type WordChanges } from "./provider";
export { en as conversationWordsEn, zh as conversationWordsZh, type ConversationWords } from "./words";
export * from "./types";

export { Conversation, ConversationHeader, ConversationOutline, type ConversationHeaderProps, type ConversationOutlineProps, type ConversationProps } from "./conversation";
export { ConversationFind, useConversationFind, type ConversationFinding, type ConversationFindProps } from "./find";
export { ConversationEmpty, ConversationFlow, ConversationSkeleton, type ConversationEmptyProps, type ConversationFlowHandle, type ConversationFlowProps, type PlaceOptions as ConversationPlaceOptions } from "./flow";
export * from "./conversation-list";

export { AttachmentChip, Message, MessageEditor, QuotedPassage, SpeakerHead, VersionSwitcher, type AttachmentChipProps, type MessageEditorProps, type MessageProps } from "./message";
export { Reasoning, type ReasoningProps } from "./reasoning";
export { Prose, type ProseProps } from "./prose";
export { CodeBlock, DiffView, TerminalView, type CodeBlockProps, type TerminalViewProps } from "./code-block";

export { ToolCard, ToolGroup, ToolInput, ToolOutputView, workSummary, type ToolCardProps, type ToolGroupProps } from "./tool-card";
export { PermissionCard, type PermissionCardProps } from "./permission";
export { QuestionCard, type QuestionCardProps } from "./question";

export { HandoffCard, HandoffForm, HandoffTrail, type HandoffCardProps, type HandoffFormProps, type HandoffTrailProps } from "./handoff";
export { ActivityBar, ActivityTimeline, PlanList, StepLine, TurnSummary, type ActivityBarProps, type TurnSummaryProps } from "./activity";
export { CompareAnswers, ExchangeCard, PresenceLine, ReviewCard, TeamPanel, type CompareAnswersProps, type ExchangeCardProps, type PresenceLineProps, type ReviewCardProps, type TeamPanelProps } from "./team";

export { ParticipantMark, ParticipantName, ParticipantStack, type ParticipantMarkProps } from "./parts/person";
export { StateMark as ConversationStateMark } from "./parts/mark";
