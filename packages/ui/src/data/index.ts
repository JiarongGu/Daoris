import "./styles/index.css";

// 表格
export { DataTable, type DataTableProps } from "./table/DataTable.tsx";
export { BulkBar, DataPager, DataTableTools, type BulkBarProps, type DataPagerProps, type DataTableToolsProps } from "./table/Tools.tsx";
export { BarCell, StatusCell, TagsCell, TitleCell, type BarCellProps, type StatusCellProps, type TagsCellProps, type TitleCellProps } from "./table/cells.tsx";
export { emptyView as emptyTableView } from "./table/layout.ts";
export { downloadCsv, toCsv } from "./table/csv.ts";
export type { CellContext, CellEditor, CellValue, DataColumn, DataTableHandle, DataTableView, Density, MoreRows, PinSide, RowAction, SortDirection, SortRule } from "./table/types.ts";

// 筛选
export { FilterBar, ViewTabs, type FilterBarProps, type SavedView, type ViewTabsProps } from "./filter/FilterBar.tsx";
export { FacetList, PeriodPicker, periodRange, RangeHistogram, type FacetListProps, type NumberRange, type Period, type PeriodPickerProps, type RangeHistogramProps } from "./filter/Facets.tsx";
export { choiceOf, filterRows, newRule, setRule, toggleChoice, useFilters, type FacetValue, type FilterField, type FilterInput, type FilterKind, type FilterOp, type FilterOption, type FilterResult, type FilterRule, type FilterValue } from "./filter/model.ts";

// 图表
export { TrendChart, type IndexRange, type TrendChartProps, type TrendLimit, type TrendMark, type TrendSeries } from "./chart/TrendChart.tsx";
export { BarChart, type BarCategory, type BarChartProps, type BarSeries } from "./chart/BarChart.tsx";
export { DonutChart, type DonutChartProps, type Slice } from "./chart/DonutChart.tsx";
export { ScatterChart, type ScatterAxis, type ScatterChartProps, type ScatterGroup, type ScatterPoint } from "./chart/ScatterChart.tsx";
export { Treemap, type TreemapProps, type TreeNode } from "./chart/Treemap.tsx";
export { CalendarHeat, HeatGrid, type CalendarHeatProps, type HeatGridProps, type HeatValue } from "./chart/HeatGrid.tsx";
export { Sparkline, type SparklineProps } from "./chart/Sparkline.tsx";
export { FunnelChart, Meter, RankBars, SplitMeter, type FunnelChartProps, type FunnelStep, type MeterProps, type RankBarsProps, type RankItem, type SplitMeterProps, type SplitPart } from "./chart/Bars.tsx";
export { ChartLegend, ChartTable, ChartViewContext, type ChartLegendProps, type ChartTableData, type ChartTableProps, type LegendItem } from "./chart/frame.tsx";

// 指标
export { Delta, Metric, MetricGroup, RollingNumber, type DeltaProps, type MetricGroupProps, type MetricProps, type RollingNumberProps } from "./metric/Metric.tsx";

// 时间线
export { Timeline, type TimelineEvent, type TimelineProps } from "./timeline/Timeline.tsx";
export { SpanTimeline, type Span, type SpanTimelineProps } from "./timeline/SpanTimeline.tsx";
export { UpcomingTimeline, type UpcomingItem, type UpcomingTimelineProps } from "./timeline/Upcoming.tsx";

// 明细与钻取
export { Facts, type Fact, type FactsProps } from "./detail/Facts.tsx";
export { DataTree, type DataTreeProps } from "./detail/DataTree.tsx";
export { DetailPane, DrillStage, DrillTrail, useDrill, useDrillStage, type DetailPaneProps, type Drill, type DrillOptions, type DrillStageProps, type DrillStep, type DrillTrailProps } from "./drill/Drill.tsx";

// 状态
export { DataPanel, DataSkeleton, DataState, Freshness, type DataPanelProps, type DataStateProps, type DataStatus, type FreshnessProps, type SkeletonShape } from "./state/DataPanel.tsx";
export { DataNotice, type DataNoticeProps, type NoticeKind } from "./state/DataNotice.tsx";

// 写法与词。体积、相对时间、时刻组件在 foundation
export { addDays, dayKey, formatDate, formatDuration, formatMoney, formatNumber, formatPercent, type DateShape, type NumberStyle } from "./core/format.ts";
export { dataChinese, dataEnglish, DataWordsProvider, type DataWords, type DataWordsProviderProps } from "./core/words.tsx";
export type { DataColor } from "./core/palette.ts";
