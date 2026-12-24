import "./displays.css";

// 面板：一个、一列、一次看一个、一行小牌子，以及界面上留给它们的位置
export { DisplayPanel, type DisplayExtras, type DisplayPanelProps } from "./Panel.tsx";
export {
  DisplayList, DisplaySlot, DisplayStrip, DisplayTabs,
  type DisplayListProps, type DisplayOpening, type DisplaySlotProps, type DisplayStripProps, type DisplayTabsProps,
} from "./List.tsx";

// 内容：按种类分派，以及画法里会用到的零件
export { DisplayBlocks, DisplayValue, type DisplayBlocksProps, type DisplayValueProps } from "./Blocks.tsx";
export { DisplayBoundary, type DisplayBoundaryProps } from "./Boundary.tsx";
export { DisplayLink, displayPlace, DisplayProvider, type DisplayLinkProps, type DisplayPlace, type DisplayProviderProps } from "./host.tsx";
export { displayRenderer, displaysIn, isDisplayBlock } from "./core.ts";

export { displayChinese, displayEnglish, type DisplayWords } from "./words.tsx";
export type {
  Display, DisplayAction, DisplayActionEvent, DisplayActionName, DisplayBlock, DisplayCell, DisplayDrawing, DisplayOpenChange, DisplayOpenReason,
  DisplayProblem, DisplayProblemReason, DisplayRenderer, DisplayRendererEntry, DisplayRenderers, DisplaySpot, DisplayState, DisplayTarget, DisplayVisit,
} from "./types.ts";
