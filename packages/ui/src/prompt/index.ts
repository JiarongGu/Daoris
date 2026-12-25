/* 输入这一侧的全部公开内容。用法见 README.md。 */

export * from "./types.ts";
export { PromptProvider, en as promptWordsEn, usePromptWords, zh as promptWordsZh, type PromptProviderProps, type PromptWordChanges, type PromptWords } from "./words.tsx";

export { draftLength, draftOf, draftText, emptyDraft, isBlank, isToken, parseDraft, rebaseDraft, replaceDraft, sameDraft, sliceDraft, tidyDraft, tokensIn, trimDraft } from "./core/draft.ts";
export { findTrigger, type TriggerMatch, type TriggerRule } from "./core/trigger.ts";
export { OptionList, type OptionItem, type OptionListProps } from "./core/options.tsx";

export { PromptComposer, type DictationCapability, type PromptComposerProps } from "./composer/PromptComposer.tsx";
export { Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerFoot, ComposerMode, ComposerShelf, FootLine, mentionsOf, type ComposerBarProps, type ComposerEditorProps, type ComposerFootProps, type ComposerProps } from "./composer/Composer.tsx";
export { useComposer, useComposerKey, type ComposerValue, type ComposerVariant, type FilesVia, type SendKey } from "./composer/context.ts";
export { ActivityWords, SendButton, SendControl, StopButton, type SendButtonProps, type SendControlProps } from "./composer/SendControl.tsx";
export { EditComposer, type EditComposerProps } from "./composer/EditComposer.tsx";

export { PromptEditor, type PromptEditorHandle, type PromptEditorProps } from "./editor/PromptEditor.tsx";
export { DraftView, type DraftViewProps } from "./editor/DraftView.tsx";
export { TokenChip } from "./editor/TokenChip.tsx";

export { AttachmentCard, AttachmentTray, asAttachment, type AttachmentCardProps, type AttachmentTrayProps } from "./attach/AttachmentTray.tsx";
export { QuoteStrip, type QuoteStripProps } from "./attach/QuoteStrip.tsx";
export { ContextBreakdown, ContextMeter, ContextRing, type ContextBreakdownProps, type ContextMeterProps, type ContextRingProps } from "./attach/ContextMeter.tsx";

export { ModelCatalogue, type CatalogueNote, type ModelCatalogueProps } from "./pickers/ModelCatalogue.tsx";
export { findModels, type ModelHit } from "./pickers/catalogue.ts";
export { ModelField, type ModelFieldProps } from "./pickers/ModelField.tsx";
export { ModelPicker, RunPicker, type ModelPickerProps, type RunPickerProps } from "./pickers/ModelPicker.tsx";
export { EffortControl, EffortField, EffortPicker, type EffortChipProps, type EffortFieldProps, type EffortPickerProps } from "./pickers/EffortPicker.tsx";
export { RunRoster, type RunRosterProps, type RunSeat } from "./pickers/RunRoster.tsx";
export { RunSwitch, type RunSwitchProps } from "./pickers/RunSwitch.tsx";
export { AccountList, AccountPicker, UsageWindows, type AccountListProps, type AccountPickerProps } from "./pickers/AccountPicker.tsx";
export { BudgetControl, BudgetPicker, budgetText, type BudgetControlProps } from "./pickers/BudgetPicker.tsx";
export { RunReadout, type RunReadoutProps } from "./pickers/RunReadout.tsx";
export { accountsOf, compareRun, effortsOf, fitRun, modelOn, varies, type RunDifference, type RunField } from "./pickers/run.ts";
export { PermissionPicker, nextPermission, type PermissionPickerProps } from "./pickers/PermissionPicker.tsx";
export { OptionPicker, PlacePicker, type OptionPickerProps, type PlacePickerProps } from "./pickers/PlacePicker.tsx";
export { RecipientLine, RecipientParts, RecipientPicker, RecipientSeats, type Recipient, type RecipientLineProps, type RecipientMore, type RecipientPartsProps, type RecipientPickerProps, type RecipientSeatsProps } from "./pickers/RecipientPicker.tsx";
export { ToolMenu, type ToolMenuProps } from "./pickers/ToolMenu.tsx";
export { PickerChip, PromptChip, type ChipTone, type PickerChipProps, type PromptChipProps } from "./parts/chip.tsx";
export { Segments, SwitchRow, type SegmentsProps, type SwitchRowProps } from "./parts/controls.tsx";
export { EntryMenu, type EntryMenuProps } from "./parts/menu.tsx";

export { PromptQueue, type PromptQueueProps } from "./queue/PromptQueue.tsx";
export { DeliveryReceipt, DeliveryTrail, deliveryStages, slowestStage, type DeliveryReceiptProps, type DeliveryTrailProps } from "./queue/DeliveryReceipt.tsx";
export { ComposerNotice, LimitNotice, type ComposerNoticeProps, type LimitNoticeProps } from "./queue/Notice.tsx";

export { FollowUps, StarterPrompts, type FollowUpsProps, type StarterPromptsProps } from "./suggest/Starters.tsx";
export { PromptHistory, type PromptHistoryProps } from "./suggest/History.tsx";
export { PromptLibrary, TemplateForm, type PromptLibraryProps, type TemplateFormProps } from "./suggest/Library.tsx";
export { fillTemplate, parseTemplate, type ParsedTemplate, type TemplateBlank, type TemplatePart } from "./suggest/template.ts";
export { IntentSwitch, TaskFields, type IntentOption, type TaskField } from "./suggest/TaskFields.tsx";
export { ShortcutSheet, type ShortcutSheetProps } from "./suggest/ShortcutSheet.tsx";

export { DictateButton, DictationPanel, type DictateButtonProps, type DictationPanelProps } from "./voice/Dictation.tsx";
export { VoiceCall, VoiceOrb, type VoiceCallProps } from "./voice/VoiceCall.tsx";
export { Waveform, type WaveformProps } from "./voice/Waveform.tsx";
export { createLevelFeed, joinSpeech, quietVoice, reduceVoice, useVoice, voiceSpent, type LevelFeed } from "./voice/state.ts";

export { ComposerSwitch, PermissionRequest, QuestionRequest, RequestCard, RequestChoices, useChoiceKeys, type ComposerSwitchProps, type PermissionRequestProps, type QuestionRequestProps, type RequestCardProps, type RequestChoicesProps } from "./request/RequestDock.tsx";
export { nextRequest, RequestList, type RequestItem, type RequestListProps } from "./request/RequestList.tsx";
