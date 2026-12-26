export { OperationsProvider, operationsWords, useOperationsSettings, type OperationsProviderProps, type OperationsSettings } from "./Settings.tsx";
export type { OperationsWords } from "./words.ts";
export type * from "./types.ts";

// 归类和计数：不带界面
export { countPhases, groupOf, groupRuns, isLive, phaseGroups } from "./core/lifecycle.ts";
export { workdays, type RuleCheck, type ScheduleRule } from "./core/schedule.ts";
export { CountdownText } from "./parts/Bits.tsx";
export { accountLevel, freeAt, levelOf, tightest, type AccountData, type LimitLevel, type LimitWindow } from "./core/limits.ts";
export { type Attempt, type LoopFinding } from "./core/loops.ts";
export { type CrewAgent, type CrewIssue, type CrewLoad, type CrewRole, type CrewTurn } from "./core/crew.ts";
export { carried, sizeOf, wayOf, type CarryItem, type CarryPlan, type CarryWay } from "./core/carry.ts";

// 运行
export { PhaseMark, PhaseTag, RunNotice, type PhaseMarkProps, type RunNoticeProps } from "./run/Phase.tsx";
export { RunControls, type RunControlsProps } from "./run/RunControls.tsx";
export { RunCounts, RunList, RunRow, type RunCountsProps, type RunListProps } from "./run/List.tsx";
export { RunHeader, type RunHeaderProps } from "./run/RunHeader.tsx";
export { CheckpointList, StageTrack, type CheckpointListProps, type StageTrackProps } from "./run/Stages.tsx";

// 后台任务与程序
export { BackgroundList, BackgroundRow, BackgroundTray, OutputTail, type BackgroundListProps, type BackgroundRowProps, type OutputTailProps } from "./background/Background.tsx";

// 地点、转移与手动接管
export { PlaceChip, PlaceList, RunPlacePicker, SetupProgress, type PlaceListProps, type RunPlacePickerProps, type SetupProgressProps } from "./environment/Place.tsx";
export { MoveDialog, type MoveDialogProps, type MoveRequest } from "./environment/MoveDialog.tsx";
export { GiveBackDialog, TakeoverBar, type GiveBackDialogProps, type GiveBackDraft, type GiveBackNext, type TakeoverBarProps } from "./manual/Manual.tsx";

// 定时与遥控
export { OutcomeStrip, ScheduleList, ScheduleRow, UpcomingRuns, useRuleText, type Missed, type Overlap, type ScheduleData, type ScheduleHandlers, type ScheduleListProps, type UpcomingRunsProps } from "./schedule/Schedule.tsx";
export { RuleField, ScheduleEditor, type RuleFieldProps, type ScheduleDraft, type ScheduleEditorProps } from "./schedule/Editor.tsx";
export { LinkBanner, PairingCard, RemotePanel, type LinkBannerProps, type PairingCardProps, type RemotePanelProps } from "./remote/Remote.tsx";

// 额度、资源与上下文切换
export { AccountCard, LimitBoard, LimitMeter, LimitNotice, ResourcePanel, useLimitLines, type AccountHandlers, type LimitBoardProps, type LimitChoice, type LimitLine, type LimitMeterProps, type LimitNoticeProps, type ResourceData, type ResourcePanelProps } from "./limits/Limits.tsx";
export { RelayDialog, RelayPanel, type RelayDialogProps, type RelayItem, type RelayNext, type RelayPanelProps, type RelayStep, type RelayWay } from "./switching/Relay.tsx";
export { CarryList, SwitchDialog, SwitchForm, type CarryListProps, type CarryMiss, type SwitchDialogProps, type SwitchFormProps, type SwitchRequest, type SwitchTarget } from "./switching/Switch.tsx";

// 编队与质量
export { BatonTrack, CrewBoard, type BatonTrackProps, type CrewBoardProps, type CrewWork } from "./crew/Crew.tsx";
export { CrewLine, LoadBar, type CrewLineProps } from "./crew/Line.tsx";
export { LoopNotice, RepairRounds, ReviewGate, type OwnDecision, type ReviewRound, type LoopChoice, type LoopNoticeProps, type RepairRoundsProps, type ReviewGateProps } from "./quality/Quality.tsx";

// 通知、恢复与总览
export { AlertBell, AlertCenter, AlertRow, type AlertCenterProps, type AlertHandlers, type AlertView } from "./alerts/Alerts.tsx";
export { RecoveryPanel, type RecoveryPanelProps } from "./alerts/RecoveryPanel.tsx";
export { OperationsCenter, type CenterSection, type OperationsCenterProps } from "./center/OperationsCenter.tsx";
