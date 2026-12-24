import { createContext, use, useMemo, type ReactNode } from "react";
import { useWords } from "../../foundation/words.tsx";

/** 数据组件自己会说的话。跟随外层语言，也可以逐句替换。 */
export interface DataWords {
  // 状态
  loading: string; refreshing: string; retry: string; refresh: string;
  empty: string; emptyNote: string; noMatch: string; noMatchNote: string; clearFilters: string;
  failed: string; failedNote: string; denied: string; deniedNote: string; offline: string; offlineNote: string;
  partial: string; stale: string; updated: (when: string) => string;
  // 通用
  close: string; back: string; apply: string; reset: string; clear: string; done: string; save: string; cancel: string; remove: string; more: string;
  search: string; copy: string; copied: string; copyFailed: string; all: string; none: string; yes: string; no: string; total: string; other: string;
  others: (count: number) => string; showAll: (count: number) => string; showLess: string; expand: string; collapse: string; expandAll: string; collapseAll: string;
  selected: (count: number) => string; rows: (count: number) => string; rowsOf: (count: number, total: number) => string;
  // 表格
  table: string; selectAll: string; selectRow: string; rowActions: string; rowDetail: string; columnMenu: (name: string) => string; resizeColumn: (name: string) => string;
  sortAsc: string; sortDesc: string; sortClear: string; sortedAsc: string; sortedDesc: string; pinLeft: string; pinRight: string; unpin: string; hideColumn: string; fitColumn: string;
  groupBy: string; groupByThis: string; ungroup: string; noGroup: string; columns: string; density: string; densities: Record<"compact" | "cozy" | "roomy", string>;
  sort: string; exportCsv: string; resetView: string; moveUp: string; moveDown: string; loadMore: string; loadingMore: string; loadFailed: string; atEnd: string;
  edit: string; saving: string; invalid: string; summary: string; clearSelection: string; moved: (name: string, position: number) => string; copiedCells: string;
  page: (page: number, pages: number) => string; previousPage: string; nextPage: string; firstPage: string; lastPage: string; perPage: string; goToPage: string;
  // 筛选
  addFilter: string; filters: string; filterBy: string; removeFilter: (name: string) => string; editFilter: (text: string) => string; values: string; minimum: string; maximum: string; from: string; to: string;
  ops: Record<string, string>; opsShort: Record<string, string>; lastDays: (days: number) => string; today: string; yesterday: string; customPeriod: string; allTime: string; period: string;
  views: string; saveView: string; updateView: string; viewName: string; renameView: string; deleteView: string; changed: string; range: string; searchValues: string; noValues: string;
  // 图表
  chart: string; asChart: string; asTable: string; legend: string; hideSeries: (name: string) => string; showSeries: (name: string) => string; category: string;
  chartKeys: string; zoomIn: string; zoomOut: string; zoomFit: string; less: string; moreOf: string; share: string; dropped: (text: string) => string; kept: string; of: (whole: string) => string;
  unreported: string; noRecord: string; atLeast: (text: string) => string; partlyRead: string; earlierDays: (count: number) => string; inTime: (time: string) => string;
  upLevel: string; previous: string; openPart: (name: string) => string; now: string; overview: string; clearRange: string;
  // 指标
  up: string; down: string; flat: string; versus: string; goal: string; noData: string; left: (text: string) => string;
  // 时间线
  timeline: string; loadEarlier: string; similar: (count: number) => string; hideSimilar: string; running: string; newer: (count: number) => string; spans: string;
  // 明细与钻取
  path: string; copyPath: string; copyValue: string; items: (count: number) => string; fields: (count: number) => string; previousItem: string; nextItem: string; closeDetail: string; resizePane: string; trail: string; notSet: string;
  positionOf: (at: number, total: number) => string;
}

const grouped = (count: number) => count.toLocaleString("zh-CN");

export const dataChinese: DataWords = {
  loading: "正在取数据", refreshing: "正在更新", retry: "重试", refresh: "刷新",
  empty: "还没有数据", emptyNote: "有了记录之后会出现在这里。", noMatch: "没有符合条件的结果", noMatchNote: "放宽或清除筛选条件再看看。", clearFilters: "清除筛选",
  failed: "数据没有取到", failedNote: "原来的内容没有变，可以再试一次。", denied: "没有查看权限", deniedNote: "请向负责人申请这份数据的访问。", offline: "现在离线", offlineNote: "连上之后会自动更新，先看上次留下的。",
  partial: "只取到一部分", stale: "可能不是最新", updated: (when) => `${when}更新`,
  close: "关闭", back: "返回", apply: "应用", reset: "重置", clear: "清空", done: "完成", save: "保存", cancel: "取消", remove: "移除", more: "更多",
  search: "搜索", copy: "复制", copied: "已复制", copyFailed: "没能复制", all: "全部", none: "无", yes: "是", no: "否", total: "合计", other: "其他",
  others: (count) => `另外 ${grouped(count)} 项`, showAll: (count) => `显示全部 ${grouped(count)} 项`, showLess: "收起", expand: "展开", collapse: "收起", expandAll: "全部展开", collapseAll: "全部收起",
  selected: (count) => `已选 ${grouped(count)} 项`, rows: (count) => `${grouped(count)} 条`, rowsOf: (count, total) => `${grouped(count)} / ${grouped(total)} 条`,
  table: "数据表格", selectAll: "全选", selectRow: "选择此行", rowActions: "行操作", rowDetail: "展开详情", columnMenu: (name) => `${name}的列菜单`, resizeColumn: (name) => `调整${name}的列宽`,
  sortAsc: "升序排列", sortDesc: "降序排列", sortClear: "取消排序", sortedAsc: "升序", sortedDesc: "降序", pinLeft: "固定在左侧", pinRight: "固定在右侧", unpin: "取消固定", hideColumn: "隐藏此列", fitColumn: "按内容调整列宽",
  groupBy: "分组", groupByThis: "按此列分组", ungroup: "取消分组", noGroup: "不分组", columns: "列", density: "行高", densities: { compact: "紧凑", cozy: "适中", roomy: "宽松" },
  sort: "排序", exportCsv: "导出 CSV", resetView: "恢复默认视图", moveUp: "上移", moveDown: "下移", loadMore: "加载更多", loadingMore: "正在加载更多", loadFailed: "后面的没有加载出来", atEnd: "已经到底了",
  edit: "编辑", saving: "正在保存", invalid: "这个值不能用", summary: "合计", clearSelection: "取消选择", moved: (name, position) => `${name}移到第 ${position} 列`, copiedCells: "已复制到剪贴板",
  page: (page, pages) => `第 ${grouped(page)} 页，共 ${grouped(pages)} 页`, previousPage: "上一页", nextPage: "下一页", firstPage: "第一页", lastPage: "最后一页", perPage: "每页", goToPage: "跳到",
  addFilter: "添加筛选", filters: "筛选条件", filterBy: "按什么筛选", removeFilter: (name) => `移除“${name}”条件`, editFilter: (text) => `修改条件：${text}`, values: "取值", minimum: "最小", maximum: "最大", from: "从", to: "到",
  ops: { contains: "包含", lacks: "不包含", is: "等于", starts: "开头是", min: "不小于", max: "不大于", between: "介于", any: "是其中之一", not: "不是", within: "最近", since: "不早于", until: "不晚于", empty: "为空", filled: "不为空" },
  opsShort: { contains: "含", lacks: "不含", is: "是", starts: "开头", min: "≥", max: "≤", between: "", any: "", not: "不是", within: "", since: "自", until: "至", empty: "为空", filled: "不为空" },
  lastDays: (days) => `近 ${days} 天`, today: "今天", yesterday: "昨天", customPeriod: "自定日期", allTime: "全部时间", period: "时间范围",
  views: "视图", saveView: "存为视图", updateView: "更新视图", viewName: "视图名称", renameView: "重命名", deleteView: "删除视图", changed: "有改动", range: "范围", searchValues: "查找取值", noValues: "没有匹配的取值",
  chart: "图表", asChart: "看图", asTable: "看表", legend: "图例", hideSeries: (name) => `隐藏${name}`, showSeries: (name) => `显示${name}`, category: "类别",
  chartKeys: "左右方向键逐点查看，回车打开", zoomIn: "放大", zoomOut: "缩小", zoomFit: "看全部", less: "少", moreOf: "多", share: "占比", dropped: (text) => `流失 ${text}`, kept: "留存", of: (whole) => `共 ${whole}`,
  unreported: "未报告", noRecord: "没有记录", atLeast: (text) => `至少 ${text}`, partlyRead: "有一部分没有报告，实际不低于这个数", earlierDays: (count) => `更早还有 ${grouped(count)} 天，这里放不下`, inTime: (time) => `${time}后`,
  upLevel: "上一级", previous: "上期", openPart: (name) => `打开${name}`, now: "现在", overview: "总览", clearRange: "取消选区",
  up: "上升", down: "下降", flat: "持平", versus: "较上期", goal: "目标", noData: "暂无数据", left: (text) => `剩余 ${text}`,
  timeline: "时间线", loadEarlier: "看更早的", similar: (count) => `还有 ${count} 条相近的活动`, hideSimilar: "收起相近的活动", running: "进行中", newer: (count) => `${count} 条新活动`, spans: "时间跨度",
  path: "路径", copyPath: "复制路径", copyValue: "复制内容", items: (count) => `${count} 项`, fields: (count) => `${count} 个字段`, previousItem: "上一条", nextItem: "下一条", closeDetail: "关闭详情", resizePane: "调整详情宽度", trail: "当前位置", notSet: "未填写",
  positionOf: (at, total) => `第 ${grouped(at)} 条，共 ${grouped(total)} 条`,
};

const plural = (count: number, one: string, many = one + "s") => `${count.toLocaleString("en")} ${count === 1 ? one : many}`;

export const dataEnglish: DataWords = {
  loading: "Loading data", refreshing: "Updating", retry: "Try again", refresh: "Refresh",
  empty: "Nothing here yet", emptyNote: "Records will appear here once there are some.", noMatch: "No results match", noMatchNote: "Loosen or clear the filters and look again.", clearFilters: "Clear filters",
  failed: "The data did not arrive", failedNote: "Nothing was changed. You can try again.", denied: "You cannot view this", deniedNote: "Ask its owner for access.", offline: "You are offline", offlineNote: "This updates when you reconnect. Showing what was last here.",
  partial: "Partly loaded", stale: "May be out of date", updated: (when) => `Updated ${when}`,
  close: "Close", back: "Back", apply: "Apply", reset: "Reset", clear: "Clear", done: "Done", save: "Save", cancel: "Cancel", remove: "Remove", more: "More",
  search: "Search", copy: "Copy", copied: "Copied", copyFailed: "Could not copy", all: "All", none: "None", yes: "Yes", no: "No", total: "Total", other: "Other",
  others: (count) => `${count} more`, showAll: (count) => `Show all ${count}`, showLess: "Show less", expand: "Expand", collapse: "Collapse", expandAll: "Expand all", collapseAll: "Collapse all",
  selected: (count) => `${count} selected`, rows: (count) => plural(count, "row"), rowsOf: (count, total) => `${count.toLocaleString("en")} of ${plural(total, "row")}`,
  table: "Data table", selectAll: "Select all", selectRow: "Select row", rowActions: "Row actions", rowDetail: "Show details", columnMenu: (name) => `${name} column menu`, resizeColumn: (name) => `Resize ${name}`,
  sortAsc: "Sort ascending", sortDesc: "Sort descending", sortClear: "Clear sort", sortedAsc: "ascending", sortedDesc: "descending", pinLeft: "Pin left", pinRight: "Pin right", unpin: "Unpin", hideColumn: "Hide column", fitColumn: "Fit to content",
  groupBy: "Group", groupByThis: "Group by this", ungroup: "Ungroup", noGroup: "No grouping", columns: "Columns", density: "Row height", densities: { compact: "Compact", cozy: "Cozy", roomy: "Roomy" },
  sort: "Sort", exportCsv: "Export CSV", resetView: "Reset view", moveUp: "Move up", moveDown: "Move down", loadMore: "Load more", loadingMore: "Loading more", loadFailed: "The rest did not load", atEnd: "That is everything",
  edit: "Edit", saving: "Saving", invalid: "That value cannot be used", summary: "Total", clearSelection: "Clear selection", moved: (name, position) => `${name} moved to column ${position}`, copiedCells: "Copied to the clipboard",
  page: (page, pages) => `Page ${page} of ${pages}`, previousPage: "Previous page", nextPage: "Next page", firstPage: "First page", lastPage: "Last page", perPage: "Per page", goToPage: "Go to",
  addFilter: "Add filter", filters: "Filters", filterBy: "Filter by", removeFilter: (name) => `Remove the ${name} filter`, editFilter: (text) => `Edit filter: ${text}`, values: "Values", minimum: "Min", maximum: "Max", from: "From", to: "To",
  ops: { contains: "contains", lacks: "does not contain", is: "is", starts: "starts with", min: "is at least", max: "is at most", between: "is between", any: "is any of", not: "is not", within: "in the last", since: "on or after", until: "on or before", empty: "is empty", filled: "is not empty" },
  opsShort: { contains: "contains", lacks: "lacks", is: "is", starts: "starts", min: "≥", max: "≤", between: "", any: "", not: "not", within: "", since: "from", until: "until", empty: "is empty", filled: "is set" },
  lastDays: (days) => `Last ${days} days`, today: "Today", yesterday: "Yesterday", customPeriod: "Custom dates", allTime: "All time", period: "Period",
  views: "Views", saveView: "Save as view", updateView: "Update view", viewName: "View name", renameView: "Rename", deleteView: "Delete view", changed: "Changed", range: "Range", searchValues: "Find a value", noValues: "No matching values",
  chart: "Chart", asChart: "Chart", asTable: "Table", legend: "Legend", hideSeries: (name) => `Hide ${name}`, showSeries: (name) => `Show ${name}`, category: "Category",
  chartKeys: "Use left and right to read each point, Enter to open", zoomIn: "Zoom in", zoomOut: "Zoom out", zoomFit: "Fit all", less: "Less", moreOf: "More", share: "Share", dropped: (text) => `${text} left`, kept: "Kept", of: (whole) => `of ${whole}`,
  unreported: "Unreported", noRecord: "No record", atLeast: (text) => `At least ${text}`, partlyRead: "Part of this was never reported, so it is at least this much", earlierDays: (count) => `${plural(count, "earlier day")} not shown for lack of room`, inTime: (time) => `in ${time}`,
  upLevel: "Up one level", previous: "Previous", openPart: (name) => `Open ${name}`, now: "Now", overview: "Overview", clearRange: "Clear range",
  up: "up", down: "down", flat: "no change", versus: "vs previous", goal: "Goal", noData: "No data", left: (text) => `${text} left`,
  timeline: "Timeline", loadEarlier: "Show earlier", similar: (count) => `${count} similar activities`, hideSimilar: "Hide similar activities", running: "Running", newer: (count) => `${count} new`, spans: "Spans",
  path: "Path", copyPath: "Copy path", copyValue: "Copy value", items: (count) => plural(count, "item"), fields: (count) => plural(count, "field"), previousItem: "Previous", nextItem: "Next", closeDetail: "Close details", resizePane: "Resize details", trail: "Where you are", notSet: "Not set",
  positionOf: (at, total) => `${at} of ${total}`,
};

const Override = createContext<Partial<DataWords> | null>(null);

export interface DataWordsProviderProps { words: Partial<DataWords>; children: ReactNode }

/** 只换其中几句。没给的仍跟随外层语言。 */
export function DataWordsProvider({ words, children }: DataWordsProviderProps) {
  const outer = use(Override);
  const merged = useMemo(() => ({ ...outer, ...words }), [outer, words]);
  return <Override value={merged}>{children}</Override>;
}

/** 数据组件的词，加上语言标记和“刚刚”，后两样来自外层，写时间时要用。 */
export type SpokenWords = DataWords & { locale: string; justNow: string };

export function useDataWords(): SpokenWords {
  const { locale, justNow } = useWords();
  const override = use(Override);
  return useMemo(() => ({ ...(locale.toLowerCase().startsWith("zh") ? dataChinese : dataEnglish), ...override, locale, justNow }), [locale, justNow, override]);
}
