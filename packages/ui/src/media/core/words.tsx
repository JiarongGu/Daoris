import { createContext, use, useMemo, type ReactNode } from "react";
import type { CaptionProblem } from "./captions.ts";
import type { CropHandle } from "./geometry.ts";
import type { DeckProblem } from "./deck.ts";
import { formatTime } from "./time.ts";
import type { MarkerTone, MediaKind } from "./types.ts";

/** 媒体组件自己会说的话。 */
export interface MediaWords {
  close: string;
  cancel: string;
  save: string;
  remove: string;
  edit: string;
  undo: string;
  retry: string;
  reset: string;
  loading: string;
  off: string;

  pictureFailed: string;
  picturePending: string;
  openPicture: (name: string) => string;
  albumEmpty: string;
  selectedCount: (count: number) => string;
  previous: string;
  next: string;
  position: (index: number, count: number) => string;
  details: string;
  filmstrip: string;

  zoomIn: string;
  zoomOut: string;
  zoomFit: string;
  zoomActual: string;
  zoomLevel: (percent: number) => string;
  rotateLeft: string;
  rotateRight: string;
  zoomKeys: string;
  overview: string;

  cropBox: string;
  cropKeys: string;
  cropHandle: (handle: CropHandle) => string;
  cropSize: (width: number, height: number) => string;
  ratio: string;
  ratioFree: string;
  ratioOriginal: string;
  flipX: string;
  flipY: string;
  tilt: string;
  width: string;
  height: string;
  apply: string;
  applying: string;
  cropFailed: string;

  compare: string;
  before: string;
  after: string;
  compareSlide: string;
  compareSide: string;
  compareFade: string;
  compareDifference: string;
  divider: string;
  blend: string;

  play: string;
  pause: string;
  replay: string;
  back: (seconds: number) => string;
  forward: (seconds: number) => string;
  mute: string;
  unmute: string;
  volume: string;
  rate: string;
  rateNormal: string;
  repeat: string;
  progress: string;
  live: string;
  buffering: string;
  spokenProgress: (time: number, duration: number) => string;
  playerProblem: Record<DeckProblem, string>;
  playerPending: string;
  waveform: string;
  waveformFailed: string;
  waveformLarge: string;
  section: string;
  sectionStart: string;
  sectionEnd: string;
  sectionPlay: string;
  sectionClear: string;
  fullscreen: string;
  leaveFullscreen: string;
  floating: string;
  captions: string;
  captionSize: string;
  captionSizes: Record<"small" | "medium" | "large", string>;

  markers: string;
  markerAdd: string;
  markerAddAt: (time: string) => string;
  markerLabel: string;
  markerPlaceholder: string;
  markerEmpty: string;
  markerHere: string;
  markerRemoved: (label: string) => string;
  markerTone: string;
  tones: Record<MarkerTone, string>;

  transcript: string;
  transcriptEmpty: string;
  transcriptSearch: string;
  transcriptFound: (at: number, count: number) => string;
  transcriptNone: string;
  transcriptFollow: string;
  cueStart: string;
  cueEnd: string;
  cueText: string;
  cueTimeUnreadable: string;
  cueBackwards: string;
  cueBlank: string;
  captionProblem: (problem: CaptionProblem) => string;

  kinds: Record<MediaKind, string>;
  assetLoading: string;
  assetUploading: (percent: number) => string;
  assetFailed: string;
  assetMissing: string;
  assetNoPreview: string;
  assetNone: string;
  factSize: string;
  factDimensions: string;
  factDuration: string;
  factType: string;
  factAdded: string;
}

/** 读屏念“1 分 5 秒”，不念“1 比 05”。 */
function spoken(seconds: number): string {
  const whole = Math.max(0, Math.floor(seconds));
  const parts = [
    [Math.floor(whole / 3600), "小时"], [Math.floor(whole / 60) % 60, "分"], [whole % 60, "秒"],
  ] as const;
  return parts.filter(([value]) => value > 0).map(([value, unit]) => `${value} ${unit}`).join(" ") || "0 秒";
}

export const mediaChinese: MediaWords = {
  close: "关闭",
  cancel: "取消",
  save: "保存",
  remove: "删除",
  edit: "修改",
  undo: "撤销",
  retry: "重试",
  reset: "重置",
  loading: "正在加载",
  off: "关",

  pictureFailed: "图片没有加载出来",
  picturePending: "图片还没准备好",
  openPicture: (name) => `查看 ${name}`,
  albumEmpty: "这里还没有图片",
  selectedCount: (count) => `已选 ${count} 张`,
  previous: "上一张",
  next: "下一张",
  position: (index, count) => `第 ${index} 张，共 ${count} 张`,
  details: "详细信息",
  filmstrip: "全部图片",

  zoomIn: "放大",
  zoomOut: "缩小",
  zoomFit: "适合窗口",
  zoomActual: "原始大小",
  zoomLevel: (percent) => `缩放 ${percent}%`,
  rotateLeft: "向左转",
  rotateRight: "向右转",
  zoomKeys: "加减号缩放，0 适合窗口，1 原始大小，R 旋转，放大后用方向键移动",
  overview: "缩略图，拖动可移动画面",

  cropBox: "裁剪框",
  cropKeys: "方向键移动一个像素，按住 Shift 移动十个像素",
  cropHandle: (handle) => ({
    n: "上边", s: "下边", e: "右边", w: "左边", ne: "右上角", nw: "左上角", se: "右下角", sw: "左下角",
  })[handle],
  cropSize: (width, height) => `宽 ${width}，高 ${height} 像素`,
  ratio: "比例",
  ratioFree: "自由",
  ratioOriginal: "原图",
  flipX: "左右翻转",
  flipY: "上下翻转",
  tilt: "校正倾斜",
  width: "宽",
  height: "高",
  apply: "完成裁剪",
  applying: "正在裁剪",
  cropFailed: "没能生成裁剪后的图片，原图没有变动。",

  compare: "对比方式",
  before: "之前",
  after: "之后",
  compareSlide: "拉开",
  compareSide: "并排",
  compareFade: "叠加",
  compareDifference: "差异",
  divider: "分界线",
  blend: "之后的浓度",

  play: "播放",
  pause: "暂停",
  replay: "重新播放",
  back: (seconds) => `后退 ${seconds} 秒`,
  forward: (seconds) => `前进 ${seconds} 秒`,
  mute: "静音",
  unmute: "取消静音",
  volume: "音量",
  rate: "播放速度",
  rateNormal: "正常",
  repeat: "循环播放",
  progress: "播放进度",
  live: "直播",
  buffering: "正在缓冲",
  spokenProgress: (time, duration) => `${spoken(time)}，共 ${spoken(duration)}`,
  playerProblem: {
    blocked: "需要点一下才能开始播放",
    network: "加载到一半断开了",
    decode: "文件有损坏，播不下去了",
    unsupported: "打不开这个文件，格式不受支持或文件已不在原处",
  },
  playerPending: "文件还没准备好",
  waveform: "波形",
  waveformFailed: "没能画出波形，不影响播放",
  waveformLarge: "文件较大，没有画波形",
  section: "选中的一段",
  sectionStart: "选段开头",
  sectionEnd: "选段结尾",
  sectionPlay: "循环这一段",
  sectionClear: "取消选段",
  fullscreen: "全屏",
  leaveFullscreen: "退出全屏",
  floating: "小窗播放",
  captions: "字幕",
  captionSize: "字幕大小",
  captionSizes: { small: "小", medium: "中", large: "大" },

  markers: "标记",
  markerAdd: "在此处标记",
  markerAddAt: (time) => `在 ${time} 处标记`,
  markerLabel: "标记内容",
  markerPlaceholder: "写一句话，回车保存",
  markerEmpty: "还没有标记",
  markerHere: "改到当前位置",
  markerRemoved: (label) => `已删除“${label}”`,
  markerTone: "颜色",
  tones: { accent: "陶土", neutral: "灰", success: "绿", warning: "黄", danger: "红", info: "蓝" },

  transcript: "字幕稿",
  transcriptEmpty: "还没有字幕",
  transcriptSearch: "在字幕里查找",
  transcriptFound: (at, count) => `${at} / ${count}`,
  transcriptNone: "没有找到",
  transcriptFollow: "回到正在说的这句",
  cueStart: "开始",
  cueEnd: "结束",
  cueText: "字幕内容",
  cueTimeUnreadable: "时间写成 1:23.4 这样",
  cueBackwards: "结束要晚于开始",
  cueBlank: "字幕内容不能为空",
  captionProblem: ({ line, reason }) => `第 ${line} 行${reason === "backwards" ? "的结束时间不晚于开始时间" : "的时间读不懂"}，已跳过`,

  kinds: { image: "图片", audio: "音频", video: "视频", other: "文件" },
  assetLoading: "正在读取",
  assetUploading: (percent) => `已传 ${percent}%`,
  assetFailed: "处理失败",
  assetMissing: "文件已不在原处",
  assetNoPreview: "这种文件不能在这里预览",
  assetNone: "选一个素材来预览",
  factSize: "大小",
  factDimensions: "尺寸",
  factDuration: "时长",
  factType: "类型",
  factAdded: "添加时间",
};

export const mediaEnglish: MediaWords = {
  close: "Close",
  cancel: "Cancel",
  save: "Save",
  remove: "Delete",
  edit: "Edit",
  undo: "Undo",
  retry: "Try again",
  reset: "Reset",
  loading: "Loading",
  off: "Off",

  pictureFailed: "The image did not load",
  picturePending: "The image is not ready yet",
  openPicture: (name) => `View ${name}`,
  albumEmpty: "No images here yet",
  selectedCount: (count) => `${count} selected`,
  previous: "Previous",
  next: "Next",
  position: (index, count) => `${index} of ${count}`,
  details: "Details",
  filmstrip: "All images",

  zoomIn: "Zoom in",
  zoomOut: "Zoom out",
  zoomFit: "Fit to window",
  zoomActual: "Actual size",
  zoomLevel: (percent) => `Zoom ${percent}%`,
  rotateLeft: "Rotate left",
  rotateRight: "Rotate right",
  zoomKeys: "Plus and minus zoom, 0 fits, 1 is actual size, R rotates, arrows move a zoomed image",
  overview: "Overview, drag to move the image",

  cropBox: "Crop area",
  cropKeys: "Arrow keys move one pixel, with Shift ten",
  cropHandle: (handle) => ({
    n: "Top edge", s: "Bottom edge", e: "Right edge", w: "Left edge",
    ne: "Top right corner", nw: "Top left corner", se: "Bottom right corner", sw: "Bottom left corner",
  })[handle],
  cropSize: (width, height) => `${width} by ${height} pixels`,
  ratio: "Ratio",
  ratioFree: "Free",
  ratioOriginal: "Original",
  flipX: "Flip horizontally",
  flipY: "Flip vertically",
  tilt: "Straighten",
  width: "Width",
  height: "Height",
  apply: "Crop",
  applying: "Cropping",
  cropFailed: "The cropped image could not be made. The original is unchanged.",

  compare: "Compare by",
  before: "Before",
  after: "After",
  compareSlide: "Slide",
  compareSide: "Side by side",
  compareFade: "Overlay",
  compareDifference: "Difference",
  divider: "Divider",
  blend: "Strength of after",

  play: "Play",
  pause: "Pause",
  replay: "Play again",
  back: (seconds) => `Back ${seconds} seconds`,
  forward: (seconds) => `Forward ${seconds} seconds`,
  mute: "Mute",
  unmute: "Unmute",
  volume: "Volume",
  rate: "Speed",
  rateNormal: "Normal",
  repeat: "Repeat",
  progress: "Progress",
  live: "Live",
  buffering: "Buffering",
  spokenProgress: (time, duration) => `${formatTime(time)} of ${formatTime(duration)}`,
  playerProblem: {
    blocked: "Press play to start",
    network: "The connection dropped while loading",
    decode: "The file is damaged and cannot continue",
    unsupported: "This file cannot be opened. The format is not supported or the file has moved",
  },
  playerPending: "The file is not ready yet",
  waveform: "Waveform",
  waveformFailed: "The waveform could not be drawn. Playback still works",
  waveformLarge: "Large file, waveform not drawn",
  section: "Selection",
  sectionStart: "Selection start",
  sectionEnd: "Selection end",
  sectionPlay: "Loop selection",
  sectionClear: "Clear selection",
  fullscreen: "Full screen",
  leaveFullscreen: "Leave full screen",
  floating: "Picture in picture",
  captions: "Captions",
  captionSize: "Caption size",
  captionSizes: { small: "Small", medium: "Medium", large: "Large" },

  markers: "Markers",
  markerAdd: "Mark here",
  markerAddAt: (time) => `Mark at ${time}`,
  markerLabel: "Marker text",
  markerPlaceholder: "Write a line, Enter saves",
  markerEmpty: "No markers yet",
  markerHere: "Move to current time",
  markerRemoved: (label) => `Deleted “${label}”`,
  markerTone: "Colour",
  tones: { accent: "Clay", neutral: "Grey", success: "Green", warning: "Yellow", danger: "Red", info: "Blue" },

  transcript: "Transcript",
  transcriptEmpty: "No captions yet",
  transcriptSearch: "Find in captions",
  transcriptFound: (at, count) => `${at} of ${count}`,
  transcriptNone: "Nothing found",
  transcriptFollow: "Back to the current line",
  cueStart: "Start",
  cueEnd: "End",
  cueText: "Caption text",
  cueTimeUnreadable: "Write the time like 1:23.4",
  cueBackwards: "The end must come after the start",
  cueBlank: "The caption cannot be empty",
  captionProblem: ({ line, reason }) => `Line ${line} skipped: ${reason === "backwards" ? "it ends before it starts" : "the time is unreadable"}`,

  kinds: { image: "Image", audio: "Audio", video: "Video", other: "File" },
  assetLoading: "Reading",
  assetUploading: (percent) => `${percent}% sent`,
  assetFailed: "Processing failed",
  assetMissing: "The file has moved",
  assetNoPreview: "This kind of file has no preview here",
  assetNone: "Choose something to preview",
  factSize: "Size",
  factDimensions: "Dimensions",
  factDuration: "Length",
  factType: "Type",
  factAdded: "Added",
};

const WordsContext = createContext<MediaWords>(mediaChinese);

export interface MediaWordsProviderProps {
  /** 覆盖外层词表里的这些句子；整套换成英文传 mediaEnglish。 */
  words: Partial<MediaWords>;
  children: ReactNode;
}

/** 给里面的媒体组件换一套说法。 */
export function MediaWordsProvider({ words, children }: MediaWordsProviderProps) {
  const outer = use(WordsContext);
  const merged = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return <WordsContext value={merged}>{children}</WordsContext>;
}

export const useMediaWords = (): MediaWords => use(WordsContext);
