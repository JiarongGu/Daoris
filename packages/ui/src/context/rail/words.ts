export const rail = {
  /** 一组里还没放出来的行。 */
  more: (count: number) => `还有 ${count} 项`,
  less: "收起",
  /** 标题旁的菜单。 */
  arrange: (title: string) => `整理“${title}”`,
  up: "上移",
  down: "下移",
  hide: "隐藏这一组",
  show: "恢复显示",
  /** 藏不了的原因。 */
  needed: "这里有事等你，处理完才能隐藏",
  /** 栏底的按钮。 */
  hidden: (count: number) => `已隐藏 ${count} 组`,
  ordered: "已调整顺序",
  reset: "全部恢复默认",
  /** 念给读屏的话。 */
  movedTo: (title: string, at: number, count: number) => `“${title}”移到第 ${at} 组，共 ${count} 组`,
  gone: (title: string) => `已隐藏“${title}”，可以在这一栏底部恢复`,
  back: (title: string) => `“${title}”恢复显示`,
};
