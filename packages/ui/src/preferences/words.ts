import { defineWords, useTable } from "../foundation/words.tsx";

const zh = {
  inherit: (source: string) => `沿用 · ${source}`, here: "此处已修改", restore: "恢复继承", source: "这个值写在哪里", inEffect: "生效中", covered: "已被覆盖",
  scope: "设置范围", search: "搜索设置", changed: "仅看已修改", empty: "没有符合条件的设置", reset: "清除筛选",
  save: "保存", saving: "保存中…", apply: "应用", undo: "撤销修改", discard: "放弃", keep: "保留我的修改", now: "当前值",
  expand: "查看详情", collapse: "收起", kind: "类型", allKinds: "全部类型", installed: "已安装", searchExtensions: "搜索插件、技能或连接器", noExtensions: "没有符合条件的扩展",
  running: "正在运行", next: "下次启动", review: "检查扩展", closeReview: "关闭预览", programs: "将启动的程序",
};

export type PreferenceWords = { [K in keyof typeof zh]: (typeof zh)[K] extends string ? string : (typeof zh)[K] };

const en: PreferenceWords = {
  inherit: (source) => `From ${source}`, here: "Changed here", restore: "Use inherited", source: "Where this value is written", inEffect: "In effect", covered: "Overridden",
  scope: "Settings for", search: "Search settings", changed: "Changed only", empty: "No settings match", reset: "Clear filters",
  save: "Save", saving: "Saving…", apply: "Apply", undo: "Undo changes", discard: "Discard", keep: "Keep mine", now: "Value now",
  expand: "Details", collapse: "Show less", kind: "Kind", allKinds: "All kinds", installed: "Installed", searchExtensions: "Search plugins, skills and connectors", noExtensions: "No extensions match",
  running: "Running now", next: "At next start", review: "Review extension", closeReview: "Close preview", programs: "Programs it will start",
};

export const preferenceWords = defineWords<PreferenceWords>("preferences", zh, en);
export const usePreferenceWords = (): PreferenceWords => useTable(preferenceWords);
