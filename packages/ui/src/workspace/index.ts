import "./styles/base.css";
import "./styles/people.css";
import "./styles/board.css";
import "./styles/lists.css";
import "./styles/discussion.css";
import "./styles/review.css";
import "./styles/inbox.css";

export type { Awaitable, Hue, Person, PersonKind, Presence, Size, TimeInput, Tone } from "./types.ts";

export { Avatar, AvatarStack, PersonChip, PersonLine, describePerson } from "./People.tsx";
export type { AvatarProps, AvatarStackProps, PersonChipProps, PersonLineProps } from "./People.tsx";

export { AssigneePicker, PeoplePalette, matchPerson } from "./AssigneePicker.tsx";
export type { AssigneeOption, AssigneePickerProps, PeoplePaletteProps } from "./AssigneePicker.tsx";

export { Participants } from "./Participants.tsx";
export type { Duty, Participant, ParticipantsProps } from "./Participants.tsx";

export { Workload } from "./Workload.tsx";
export type { WorkloadEntry, WorkloadProps } from "./Workload.tsx";

export { PRIORITY_LABEL, PriorityMark, PriorityPicker, StatusDot, StatusPicker } from "./StatusPicker.tsx";
export type { Priority, PriorityPickerProps, StatusOption, StatusPickerProps } from "./StatusPicker.tsx";

export { TaskCard } from "./TaskCard.tsx";
export type { TaskCardProps, TaskData, TaskLabel } from "./TaskCard.tsx";

export { Board, TaskBoard } from "./Board.tsx";
export type { BoardCardState, BoardProps, TaskBoardProps } from "./Board.tsx";
export { findCard, moveCard, translateMove } from "./boardModel.ts";
export type { BoardColumn, BoardMove } from "./boardModel.ts";
export type { MenuEntry } from "./internal/Menu.tsx";

export { Checklist } from "./Checklist.tsx";
export type { ChecklistProps } from "./Checklist.tsx";
export { applyChecklistChange, parseChecklist } from "./checklistModel.ts";
export type { ChecklistChange, ChecklistItem } from "./checklistModel.ts";

export { Poll } from "./Poll.tsx";
export type { PollProps } from "./Poll.tsx";
export { tallyPoll } from "./pollModel.ts";
export type { PollOption, PollResult, PollTally } from "./pollModel.ts";

export { CommentComposer, DiscussionThread, MentionText } from "./Discussion.tsx";
export type { CommentComposerHandle, CommentComposerProps, DiscussionThreadProps } from "./Discussion.tsx";
export { AnnotatedText } from "./AnnotatedText.tsx";
export type { AnnotatedTextProps } from "./AnnotatedText.tsx";
export { layoutNotes, resolveAnchor, segmentText } from "./discussionModel.ts";
export type { Annotation, Comment, CommentDraft, Discussion, NoteBox, ResolvedRange, TextAnchor, TextBlock, TextSegment } from "./discussionModel.ts";

export { Review, ReviewBadge } from "./Review.tsx";
export type { ReviewProps, ReviewRound, VerdictText } from "./Review.tsx";
export { summarizeReview } from "./reviewModel.ts";
export type { Reviewer, ReviewPolicy, ReviewSummary, Verdict } from "./reviewModel.ts";

export { Handoff } from "./Handoff.tsx";
export type { HandoffMaterial, HandoffProps, HandoffState } from "./Handoff.tsx";

export { Inbox } from "./Inbox.tsx";
export type { InboxProps } from "./Inbox.tsx";
export { INBOX_FILTERS, snoozeChoices } from "./inboxModel.ts";
export type { InboxAction, InboxFilter, InboxItem, SnoozeChoice } from "./inboxModel.ts";

export { Timeline } from "./Timeline.tsx";
export type { ActivityChange, ActivityEvent, TimelineProps } from "./Timeline.tsx";
