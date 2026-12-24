/*
  桌面伴随：从桌面唤起小窗、取材、改写选中的文字、放回来源、回到会话、桌面通知和托盘。
  全部只显示宿主报告的情形，再把决定交回去；不截屏、不读剪贴板、不注册快捷键、不打开链接。用法见 README.md。
*/
export type * from "./types.ts";
export { CompanionWordsProvider, companionChinese, companionEnglish, useCompanionWords, type CompanionWords, type CompanionWordsProviderProps } from "./words.tsx";

export { CompanionWindow, type CompanionWindowProps, type HideReason } from "./window/CompanionWindow.tsx";
export { CompanionHandle, dockSpot, type CompanionHandleProps, type DockEdge, type DockSpot, type HandleMove } from "./window/CompanionHandle.tsx";
export { SessionSwitch, type SessionSwitchProps } from "./window/SessionSwitch.tsx";
export { AppMark, SourceChip, type AppMarkProps, type SourceChipProps } from "./window/AppMark.tsx";

export { TrayPanel, type TrayCommand, type TrayPanelProps, type TrayShortcut } from "./tray/TrayPanel.tsx";
export { TrayIcon, trayImage, type TrayIconProps, type TrayImageOptions } from "./tray/TrayIcon.tsx";
export { groupTray, trayStatus, type TrayGroups } from "./core/tray.ts";

export { GatherBar, type GatherBarProps } from "./gather/GatherBar.tsx";
export { MaterialCard, MaterialList, type MaterialActs, type MaterialCardProps, type MaterialListProps } from "./gather/MaterialList.tsx";
export { RegionPicker, type RegionPickerProps } from "./gather/RegionPicker.tsx";
export { WindowPicker, type WindowPickerProps, type WindowShare } from "./gather/WindowPicker.tsx";
export { AppShelf, DropIntake, type AppShelfProps, type DropIntakeProps } from "./gather/DropIntake.tsx";
export { AppLinks, SharingBar, type AppLinksProps, type SharingBarProps } from "./gather/AppLinks.tsx";
export { APP_DRAG_TYPE, beginAppDrag, glanceDrop, readDrop } from "./core/drop.ts";
export { materialAttachment, sourceName } from "./core/material.ts";

export { SelectionPopup, SelectionToolbar, type SelectionPopupProps, type SelectionToolbarProps } from "./selection/SelectionToolbar.tsx";
export { RewritePanel, type RewritePanelProps } from "./selection/RewritePanel.tsx";
export { VersionCompare, type VersionCompareProps } from "./selection/VersionCompare.tsx";
export { hunksOf, mergeRevision, revisionParts, type ChangeHunk, type RevisionPart } from "./core/revise.ts";

export { DeliveryMark, ReturnBar, type DeliveryMarkProps, type ReturnBarProps } from "./deliver/ReturnBar.tsx";

export { SessionReturn, type SessionPlace, type SessionReturnProps } from "./link/SessionReturn.tsx";
export { LinkGate, type LinkGateProps } from "./link/LinkGate.tsx";
export { buildSessionLink, readSessionLink, type LinkFault, type LinkReading } from "./core/link.ts";

export { NoticeCard, NoticeStack, type NoticeActs, type NoticeCardProps, type NoticeStackProps } from "./notice/NoticeStack.tsx";
export { QuickReply, type QuickReplyProps } from "./notice/QuickReply.tsx";
export { pileNotices, type NoticePile } from "./core/notices.ts";
