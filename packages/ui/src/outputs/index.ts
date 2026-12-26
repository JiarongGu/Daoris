// 一个会话的产出从这里进来
export { OutputsProvider, useOutputs, type OutputsProviderProps, type OutputsState } from "./OutputsProvider.tsx";

// 旁边的面板：对话和产出摆在一起、清单加阅读区、收起后的一小条、入口按钮
export { OutputLayout, type OutputLayoutProps } from "./desk/OutputLayout.tsx";
export { OutputDesk, type OutputDeskProps } from "./desk/OutputDesk.tsx";
export { OutputButton, OutputStrip } from "./desk/Strip.tsx";
export { OutputTasks } from "./desk/OutputTasks.tsx";

// 对话里：一次回复交出的东西、几行摘录
export { ReplyOutputs, type ReplyOutputsProps } from "./reply/ReplyOutputs.tsx";
export { replyOutputsId, withReplyOutputs } from "./reply/place.tsx";
export { OutputExcerpt, type OutputExcerptProps } from "./reader/OutputExcerpt.tsx";

// 不需要会话的清单：分组的一行一样、有得看的先看一眼、和它并排的阅读区、阅读区的标题、离开再回来时记得的
export { Shelf, type ShelfGroup, type ShelfProps } from "./shelf/Shelf.tsx";
export { ShelfRows, type ShelfItem, type ShelfRowsProps } from "./shelf/Rows.tsx";
export { leadingPeeks, opening, type ShelfPeek, type ShelfPeekSource } from "./shelf/PeekView.tsx";
export { ShelfSplit, useBesideShelf, type ShelfSplitProps } from "./shelf/ShelfSplit.tsx";
export { createShelfMemory, type ShelfMemory } from "./shelf/memory.ts";
export { ReadingHead, type ReadingHeadProps } from "./shelf/ReadingHead.tsx";
export { ActBar, type ActBarProps, type ShelfAct, type ShelfActList } from "./shelf/Acts.tsx";

// 单独用的零件
export { OutputReader, type OutputReaderProps } from "./reader/OutputReader.tsx";
export { OutputContentView, type OutputContentViewProps } from "./reader/OutputContentView.tsx";
export { OutputList, OutputRows } from "./list/List.tsx";
export { OutputRow, type OutputRowProps } from "./list/OutputRow.tsx";
export { ExtentNote, type ExtentNoteProps } from "./parts/ExtentNote.tsx";
export { ReviewableChanges, ChangeFiles, type ReviewableChangesProps, type ChangeFilesProps } from "./parts/Changes.tsx";
export { fileIcon, OutputMark, OutputThumb, outputIcon, type OutputMarkProps, type OutputThumbProps } from "./parts/Mark.tsx";

// 从对话取产出，和不碰界面的算法
export { outputsFromConversation, pieceOfCall, type ConversationOutputs, type FromConversationOptions } from "./core/conversation.ts";
export {
  bundle as bundleOutputs, groupByTurn as groupOutputs, isDelivery, isLive as isOutputLive, isOutdated as isOutputOutdated, joinOutputs, latestOutput, outlineOf, outputOfCall, outputKey, outputOrder, outputsOf, searchOutputs,
  type OutputBundle, type OutputGroup, type OutputOutline, type OutputStop,
} from "./core/gather.ts";

export { outputsWords, type OutputsWords } from "./words.ts";
export type {
  OutputChange, OutputColumn, OutputContent, OutputExtent, OutputHandlers, OutputItem, OutputKind, OutputLoadRequest, OutputPiece, OutputPlacement,
  OutputSection, OutputShown, OutputState, OutputsView, OutputTurn,
} from "./types.ts";
