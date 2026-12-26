export type { MenuEntry as ConversationMenuEntry } from "../navigation/overlay/Menu.tsx";
// The conversation: its flow and everything that can stand in it, the list of conversations, and work that passes between agents.
export { ConversationProvider, useConversationSettings, type ConversationProviderProps, type ConversationSettings } from "./ConversationProvider";
export { conversationWords } from "./ConversationProvider";
export type { ConversationWords } from "./words";
export * from "./types";

export { Conversation, ConversationHeader, ConversationOutline, type ConversationHeaderProps, type ConversationOutlineProps, type ConversationProps } from "./Conversation";
export { ConversationFind, useConversationFind, type ConversationFinding, type ConversationFindProps } from "./ConversationFind";
export { ConversationEmpty, ConversationFlow, ConversationSkeleton, type ConversationEmptyProps, type ConversationFlowHandle, type ConversationFlowProps, type PlaceOptions as ConversationPlaceOptions } from "./Flow";
export * from "./ConversationList";

export { AttachmentChip, Message, MessageEditor, QuotedPassage, SpeakerHead, VersionSwitcher, type AttachmentChipProps, type MessageEditorProps, type MessageProps } from "./Message";
export { Reasoning, type ReasoningProps } from "./Reasoning";
export { MessageProse, type MessageProseProps } from "./MessageProse";
export { MessageCode, MessageDiff, MessageTerminal, type MessageCodeProps, type MessageTerminalProps } from "./CodeBlock";

export { actWords, ToolCard, ToolGroup, ToolInput, ToolOutputView, workSummary, type ToolCardProps, type ToolGroupProps } from "./ToolCard";
export { PermissionCard, type PermissionCardProps } from "./PermissionCard";
export { QuestionCard, type QuestionCardProps } from "./QuestionCard";

export { HandoffCard, HandoffTrail, type HandoffCardProps, type HandoffTrailProps } from "./Handoff";
export { ActivityBar, ActivityTimeline, PlanList, StepLine, TurnSummary, type ActivityBarProps, type TurnSummaryProps } from "./Activity";
export { CompareAnswers, ExchangeCard, PresenceLine, ReviewCard, TeamPanel, type CompareAnswersProps, type ExchangeCardProps, type PresenceLineProps, type ReviewCardProps, type TeamPanelProps } from "./Team";

export { ParticipantMark, ParticipantName, ParticipantStack, type ParticipantMarkProps } from "./parts/Person";
export { StateMark as ConversationStateMark } from "./parts/StateMark";
