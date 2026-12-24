export { OperationsProvider, useOperationsSettings, type OperationsProviderProps, type OperationsSettings, type WordChanges } from "./settings.tsx";
export { en as operationsEnglish, zh as operationsChinese, type OperationsWords } from "./words.ts";
export type * from "./types.ts";

// 规则：不带界面，宿主和测试也能用
export { actsOf, canAct, countPhases, groupOf, groupRuns, isLive, isSettled, phaseAfter, phaseGroups } from "./core/lifecycle.ts";
export { nextRuns, ruleProblem, runsPerDay, weekend, workdays, type ScheduleProblem, type ScheduleRule } from "./core/schedule.ts";
export { Countdown } from "./parts/bits.tsx";
export { accountLevel, byRoom, forecast, freeAt, levelOf, tightest, type AccountData, type Forecast, type LimitLevel, type LimitWindow } from "./core/limits.ts";
export { findLoop, type Attempt, type LoopFinding } from "./core/loops.ts";
export { acting, checkCrew, standIn, type CrewAgent, type CrewIssue, type CrewLoad, type CrewRole, type CrewTurn } from "./core/crew.ts";
export { carried, fitCarry, roomOf, sizeOf, wayOf, type CarryItem, type CarryPlan, type CarryWay } from "./core/carry.ts";

// 运行
export { PhaseMark, PhaseTag, RunNotice, type PhaseMarkProps, type RunNoticeProps } from "./run/phase.tsx";
export { RunControls, type RunControlsProps } from "./run/controls.tsx";
export { RunCounts, RunList, RunRow, type RunCountsProps, type RunListProps } from "./run/list.tsx";
export { RunHeader, type RunHeaderProps } from "./run/header.tsx";
export { CheckpointList, StageTrack, type CheckpointListProps, type StageTrackProps } from "./run/stages.tsx";

// 后台任务与程序
export { BackgroundList, BackgroundRow, BackgroundTray, OutputTail, type BackgroundListProps, type BackgroundRowProps, type OutputTailProps } from "./background/background.tsx";

// 地点、转移与手动接管
export { PlaceChip, PlaceList, PlacePicker, SetupProgress, type PlaceListProps, type PlacePickerProps, type SetupProgressProps } from "./environment/place.tsx";
export { MoveDialog, type MoveDialogProps, type MoveRequest } from "./environment/move.tsx";
export { GiveBackDialog, TakeoverBar, type GiveBackDialogProps, type GiveBackDraft, type GiveBackNext, type TakeoverBarProps } from "./manual/manual.tsx";

// 定时与遥控
export { OutcomeStrip, ScheduleList, ScheduleRow, UpcomingRuns, useRuleText, type Missed, type Overlap, type ScheduleData, type ScheduleHandlers, type ScheduleListProps, type UpcomingRunsProps } from "./schedule/schedule.tsx";
export { RuleField, ScheduleEditor, type RuleFieldProps, type ScheduleDraft, type ScheduleEditorProps } from "./schedule/editor.tsx";
export { LinkBanner, PairingCard, RemotePanel, type LinkBannerProps, type PairingCardProps, type RemotePanelProps } from "./remote/remote.tsx";

// 额度、资源与上下文切换
export { AccountCard, LimitBoard, LimitMeter, LimitNotice, ResourcePanel, useLimitLines, type AccountHandlers, type LimitBoardProps, type LimitChoice, type LimitLine, type LimitMeterProps, type LimitNoticeProps, type ResourceData, type ResourcePanelProps } from "./limits/limits.tsx";
export { RelayDialog, RelayPanel, type RelayDialogProps, type RelayItem, type RelayNext, type RelayPanelProps, type RelayStep, type RelayWay } from "./switching/relay.tsx";
export { CarryList, SwitchDialog, type CarryListProps, type SwitchDialogProps, type SwitchRequest, type SwitchTarget } from "./switching/switch.tsx";

// 编队与质量
export { BatonTrack, CrewBoard, type BatonTrackProps, type CrewBoardProps, type CrewWork } from "./crew/crew.tsx";
export { CrewLine, LoadBar, type CrewLineProps } from "./crew/line.tsx";
export { LoopNotice, readGate, RepairRounds, ReviewGate, type GateSummary, type LoopChoice, type LoopNoticeProps, type RepairRoundsProps, type ReviewGateProps } from "./quality/quality.tsx";

// 通知、恢复与总览
export { AlertBell, AlertCenter, AlertRow, type AlertCenterProps, type AlertHandlers, type AlertView } from "./alerts/alerts.tsx";
export { RecoveryPanel, type RecoveryPanelProps } from "./alerts/recovery.tsx";
export { OperationsCenter, type CenterSection, type OperationsCenterProps } from "./center/center.tsx";
