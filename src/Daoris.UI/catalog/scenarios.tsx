import { useState } from "react";
import { collections, type Collection } from "./collections.ts";

type Scenario = [name: string, exercise: string, groups: Collection["id"][]];

const desktop: Scenario[] = [
  ["账户与连接", "从个人空间切换到组织，连接另一家厂商，核对授权范围，试一次过期重连。", ["identity", "preferences"]],
  ["桌面快捷操作", "在小窗里带入选中内容或截取区域，对照修改前后，再从通知回到对话。", ["companion", "prompt", "media"]],
  ["从一个问题开始", "在同一输入栏换模型和工作方式，附上图片或项目材料，再改写推荐问题。", ["prompt", "forms", "files"]],
  ["语音与长输入", "在听写、通话、静音和断线状态之间切换，确认未发出的转写仍可编辑。", ["prompt", "media"]],
  ["长对话", "阅读流式消息，回到上一条引用，检查新消息提示、分支、重发和另问一句。", ["conversation", "prompt", "navigation"]],
  ["跟踪输出", "收起连续工具调用，打开一次后台输出。上翻后继续接收新行，确认不会被拉走。查看完整内容，再从结果跳回对应的消息。", ["conversation", "outputs", "operations", "developer"]],
  ["权限与提问", "展开工具参数，分别同意、拒绝、补充信息，检查待答请求和已答回执。", ["conversation", "operations", "preferences"]],
  ["项目与研究", "切换资料范围，检查项目指令，再从研究结论定位到原文和脚注。", ["context", "documents", "files"]],
  ["会话整理", "在分组中筛出需要答复的会话，标记未读、置顶或归档。从搜索结果回到命中位置，再切回先前草稿。", ["conversation", "navigation"]],
  ["工作环境", "比较本地、远程和独立工作目录的状态。切换并行会话并查看各自资源。", ["operations", "navigation", "files"]],
  ["后台与定时", "编排周期任务，查看下一次执行、暂停、错过的运行、失败恢复和完成通知。", ["operations", "calendar", "workspace"]],
  ["跨端接手", "在本机与异地接手之间切换，核对控制权、待确认操作、重连与取消。", ["operations", "conversation"]],
  ["文件与内容", "预览文稿、图片和影音，在表格中筛选和导出，返回最初的文件版本。", ["outputs", "files", "documents", "media", "data"]],
  ["产物与演示", "从模板打开产物，切换预览和源码，选中一处提修改，比较版本并导出。", ["artifacts", "documents", "developer"]],
  ["网页与应用预览", "改变视口，定位预览元素，发出批注，观察页面出错和操作确认时的反馈。", ["artifacts", "navigation"]],
  ["开发工作区", "跳到指定行，比较更改，检查命令输出、审阅讨论和检查状态。", ["developer", "workspace", "operations"]],
  ["键盘与窗口", "只使用键盘切换面板、呼出命令、重排分栏并关闭浮层，检查焦点回到原处。", ["navigation", "foundation"]],
  ["扩展与连接", "按能力找扩展。试用安装、连接、禁用单项、升级、遇错重试和移除。", ["preferences", "identity", "forms"]],
  ["插件与服务", "让一个插件注册自己。比较拦截和放行后的调度、接收过程，关掉面板继续发送，再开面板核对结果。", ["preferences", "displays", "data"]],
  ["扩展显示", "打开扩展的实时面板，试用自定义分块、更新内容、单块出错恢复与撤回。", ["displays", "data", "developer"]],
  ["偏好与用量", "检查个人与项目的覆盖关系、实际运行档位、订阅余量和资源变化。", ["preferences", "prompt", "operations", "data"]],
];

const purpose: Scenario[] = [
  ["协作与交接", "换人接手同一份工作，保留原材料、未决项和来源，查看交接双方的状态。", ["conversation", "workspace", "operations"]],
  ["自主组织工作", "给出简短意图，观察职责和分工变化，再从关系图追到单项进度。", ["prompt", "operations", "canvas", "workspace"]],
  ["独立复核", "对照交付者和复核者，逐条处理意见，检查修改后原结论是否仍适用。", ["conversation", "workspace", "artifacts"]],
  ["不同厂家互补", "查看可选能力、请求档位与实际运行档位，转接给另一位成员，比较结果。", ["prompt", "operations", "conversation"]],
  ["持续成长", "检查一条经验从哪来、何时被采用，纠正后查看下一次带入的内容。", ["context", "documents"]],
  ["尽量少问人", "确认同一判断已有回答，再区分新问题、重复询问与等待中的动作。", ["context", "conversation", "workspace"]],
  ["权限由人掌握", "调整不同范围的授权，从一次工具请求检查当前作用范围和实际来源。", ["preferences", "conversation", "prompt"]],
  ["长期运行", "模拟额度用尽、程序中断和恢复，查看排队与资源占用，区分订阅额度和费用。", ["operations", "data", "calendar"]],
  ["及时纠偏", "从重复活动定位根因，撤回或改派未完成的工作，保留已确认的结论。", ["operations", "conversation", "context"]],
  ["任意项目", "用一份访谈、一张图片和一篇文稿开始协作，全程不要求代码仓库。", ["media", "documents", "context", "files", "workspace"]],
  ["跨月保持一致", "沿决定与材料的版本关系回看上次结果，找出新旧依据冲突和受影响的任务。", ["context", "artifacts", "canvas", "workspace"]],
];

export function Scenarios() {
  const [mode, change] = useState<"desktop" | "purpose">("desktop");
  const [filter, select] = useState("");
  const rows = mode === "desktop" ? desktop : purpose;
  return <section className="cat-scenarios">
    <div className="cat-toolbar">
      <div>
        <button type="button" className="cat-tool" onClick={() => change("desktop")} aria-pressed={mode === "desktop"}>Claude Desktop</button>
        <button type="button" className="cat-tool" onClick={() => change("purpose")} aria-pressed={mode === "purpose"}>道衍的十一项目标</button>
      </div>
      <select aria-label="按组件分类筛选" value={filter} onChange={event => select(event.target.value)}>
        <option value="">全部分类</option>
        {collections.map(group => <option key={group.id} value={group.id}>{group.title}</option>)}
      </select>
    </div>
    {!rows.some(([, , groups]) => !filter || groups.some(id => id === filter)) && <p>该分类暂时没有关联场景。</p>}
    {rows.map(([title, exercise, groups], i) => {
      if (filter && !groups.some(id => id === filter)) return null;
      return <article key={title}>
        <span>{(i + 1).toString().padStart(2, "0")}</span>
        <div>
          <h2>{title}</h2><p>{exercise}</p>
          <div className="cat-chips">
            {groups.map(id => {
              const group = collections.find(item => item.id === id)!;
              return <a key={id} href={"#/" + id}>{group.title}{!group.Demo && " · 制作中"}</a>;
            })}
          </div>
        </div>
      </article>;
    })}
    {mode === "desktop" && <footer>功能参考
      <a href="https://support.claude.com/en/articles/18694317-get-started-with-the-new-look-in-claude" target="_blank" rel="noreferrer">会话与侧栏</a>
      <a href="https://code.claude.com/docs/en/desktop" target="_blank" rel="noreferrer">桌面工作区</a>
      <a href="https://support.claude.com/en/articles/16761823-claude-cowork-and-chat-are-one-claude" target="_blank" rel="noreferrer">对话与任务</a>
      <a href="https://support.claude.com/en/articles/9487310-what-are-artifacts-and-how-do-i-use-them" target="_blank" rel="noreferrer">产物与演示</a>
    </footer>}
  </section>;
}
