export type { MenuEntry } from "../navigation/overlay/Menu.tsx";
/* 产物与应用工作台。用法见 README.md，能动手试的例子在 Demo.tsx。 */
export * from "./types.ts";
export { ArtifactsProvider, chineseArtifacts, useArtifactWords, type ArtifactSettings, type ArtifactsProviderProps, type ArtifactWordChanges, type ArtifactWords } from "./words.tsx";
export { englishArtifacts } from "./english.ts";

/* 产物 */
export { KindMark, useKind } from "./artifact/kind.tsx";
export { ArtifactCard, type ArtifactCardProps } from "./artifact/Card.tsx";
export { ArtifactStage, RepairBox, RuntimeProblems, StageSkeleton, type ArtifactStageProps, type RuntimeProblemsProps, type StageProblem } from "./artifact/Stage.tsx";
export { ArtifactTabs, ArtifactWorkbench, type ArtifactTabsProps, type ArtifactWorkbenchProps, type WorkbenchContext, type WorkbenchSide, type WorkbenchView } from "./artifact/Workbench.tsx";
export { ChangeCount, VersionHistory, VersionNotice, VersionStepper, type VersionHistoryProps, type VersionNoticeProps, type VersionStepperProps } from "./artifact/Versions.tsx";
export { CompareView, type CompareLayout, type CompareViewProps } from "./artifact/Compare.tsx";
export { PlainSource, SourcePane, type LineRange, type PlainSourceProps, type SourceFile, type SourcePaneProps, type SourceRenderContext } from "./artifact/Source.tsx";

/* 修改 */
export { RegionPicker, RevisionComposer, RevisionList, SelectionAsk, TargetChip, type QuickAction, type RegionPickerProps, type RevisionComposerProps, type RevisionListProps, type SelectionAskProps } from "./revise/Ask.tsx";
export { AnnotationLayer, AnnotationList, AnnotationThread, type AnnotationLayerProps, type AnnotationListProps, type AnnotationThreadProps } from "./revise/Annotations.tsx";
export { tweakChanges, TweakPanel, type TweakPanelProps } from "./revise/Tweaks.tsx";
export { useTextSelection, type TextSelection } from "./revise/selection.ts";

/* 分享、导出、权限 */
export { PublishedFrame, ShareDialog, type PublishedFrameProps, type ShareAudience, type SharedPerson, type ShareDialogProps, type ShareState } from "./share/Share.tsx";
export { ExportDialog, SaveAsDialog, type ExportDialogProps, type ExportFormat, type ExportJob, type ExportPlace, type ExportRequest, type SaveAsDialogProps, type SaveAsRequest, type SavePlace } from "./share/Export.tsx";
export {
  CapabilityGate, CapabilityList, LeaveDialog, LiveStatus, QuickExport, StoragePanel, type Capability, type CapabilityGateProps, type CapabilityKind, type CapabilityListProps, type LeaveDialogProps, type LiveSource, type LiveStatusProps, type QuickExportProps,
  type StoragePanelProps, type StoredEntry,
} from "./share/App.tsx";

/* 库与模板 */
export { ArtifactLibrary, type ArtifactLibraryProps, type LibraryItem, type LibrarySort } from "./library/Library.tsx";
export { StartPanel, TemplateDialog, TemplateGallery, type ArtifactTemplate, type StartIdea, type StartPanelProps, type TemplateDialogProps, type TemplateGalleryProps } from "./library/Templates.tsx";

/* 幻灯片 */
export { SlideDeck, SlideFit, type Slide, type SlideDeckProps, type SlideRenderContext } from "./slides/Deck.tsx";
export { SlideShow, type SlideShowProps } from "./slides/Show.tsx";

/* 浏览器与应用预览 */
export { PreviewFrame, type ConsoleLevel, type ElementFacts, type PreviewEvent, type PreviewFrameProps, type PreviewHandle } from "./browser/PreviewFrame.tsx";
export { localOnlyPolicy, previewBridge } from "./browser/bridge.ts";
export {
  AddressBar, BrowserTabs, BrowserWorkbench, commonDevices, DeviceBar, ViewportFrame, type AddressBarProps, type AddressSuggestion, type BrowserPanel, type BrowserTab, type BrowserTabsProps, type BrowserWorkbenchProps, type DeviceBarProps, type DevicePreset,
  type ViewportFrameProps, type ViewportSize,
} from "./browser/Browser.tsx";
export {
  appendConsole, ConsolePanel, ElementInspector, NetworkPanel, ServerList, ShotStrip, type ConsoleEntry, type ConsolePanelProps, type ElementInspectorProps, type NetworkEntry, type NetworkPanelProps, type PreviewServer, type ServerListProps, type Shot, type ShotStripProps,
} from "./browser/Inspect.tsx";
export {
  AgentPointer, BrowserActivity, ControlBanner, SiteActionRequest, SitePlanRequest, SiteRuleList, type AgentPointerProps, type BrowserAction, type BrowserActionKind, type ControlBannerProps, type SiteAction, type SiteActionKind, type SiteActionRequestProps, type SiteAllowance,
  type SiteField, type SitePlan, type SiteRule,
} from "./browser/Agent.tsx";

/* 数据驱动的小控件与菜单，自己组装时可用 */
export { ControlList, controlDefault, missingControls, type Control, type ControlListProps, type ControlValue, type ControlValues } from "./core/controls.tsx";
