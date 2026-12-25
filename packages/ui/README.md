# 道衍组件库

这是一个独立的 React 19 组件库。不需要启动桌面、服务、账号或模型。文档的结构和 Markdown 的读法来自同一仓库的 `@daoris/documents`，它没有依赖，也不含 React。

## 本地使用

用 Node 26 在仓库根目录执行 `npm ci -w @daoris/ui`，只装这个库要的东西，不装桌面。然后在本目录用 `npm run dev` 打开目录。首次运行时终端会显示本机地址。按 Ctrl K 搜索中文用途、英文导出名或属性。输入完整名称后按回车可直达接口，切到源码会标出相关的用法。每组的预览在独立文档里运行，可以调整宽度、切换日夜、重置状态和查看示例源码。切换主题或查看接口和源码会保留当前示例。独立打开可用整个窗口试键盘、菜单和拖放。

- `npm run gallery` 写出静态站点 `site/` 和可直接打开的 `site/gallery.html`。
- `npm test` 跑库自己的测试，不需要桌面和浏览器。
- `npm run build` 生成 ES 模块、样式和 TypeScript 声明到 `dist/`。React 和 React DOM 由使用方提供。声明由 `emit-types.ts` 写出，里面引用的都是成品文件名，用打包器或按 Node 方式解析的工程都能读到完整类型。先构建文档包：`npm run build -w @daoris/documents`。
- `npm run typecheck` 检查库、目录和示例，不启动桌面。
- 打包用 `npm pack ./dist`。`dist/` 里有自己的清单、说明和许可，文档包也随在里面，装这一个压缩包就够了。本目录的清单指向源码，给同一仓库的程序用，不要直接在这里打包。
- 构建后运行 `npm run test:package`，按 NodeNext 规则检查成品声明，能发现缺少扩展名的导入和失效的样式引用。

## 试用桌面助手的几个常见动作

- 在“工作中的会话”里打开图书馆延时开放建议书。点引用编号，再打开原文，到对应会话查看那一版客流表或一段访谈。按 Alt + ← 或点“回去接着看”回到建议书。回答值守和闭馆问题，观察费用表和建议书怎样一起更新。导出会下载示例中的 CSV 或 Markdown。
- 在“对话与产物”里附上材料开始提问。打开回复里的成稿，改一段文字，看看比较视图和原始版本。切换会话后再回来，检查未发草稿和成稿面板。
- 在“会话与活动”里定位到需要答复的一项，检查它与当前会话的后台活动和阅读位置。
- 在“输出与交付”中对照进行中的输出和可取回的成果。留意屏幕上看得到多少，完整结果存放在哪儿，哪一条回复生成了它。
- 在“转接与复核”中把三段访谈交给团队。模拟转交失败、改派、补充信息与再次复核。已答事项与新问题分开显示。

## 使用方式

```tsx
import { Foundation, Preferences } from "@daoris/ui";
import "@daoris/ui/style.css";

export function Extensions({ items, onAction }: Preferences.ExtensionCatalogProps) {
  return <div data-theme="light">
    <Foundation.Button onClick={() => onAction("catalog", "refresh")}>检查更新</Foundation.Button>
    <Preferences.ExtensionCatalog items={items} onAction={onAction} />
  </div>;
}
```

根节点的 `data-theme` 取 `light` 或 `dark`，留空时颜色跟随系统。每组按命名空间导出，也有独立模块入口。例如只用设置卡时可以写 `import { ExtensionCard } from "@daoris/ui/preferences"`，再引入 `@daoris/ui/style.css`。同一组件在两种入口下共享实现。组件将动作交给调用方，当前状态来自调用方的值或组件本地交互。涉及账号、模型、驱动、网络、存储、进程与设备的实际操作由使用方提供。道衍桌面通过已有的 `VIEWS` 事件和操作接入，接线放在使用方。换模型厂商由驱动层处理。示例不需要用户的私有数据。

## 范围与约定

目录的“组合示例”演示多个组件怎样通过回调共享一次操作的状态。示例只使用本地数据，支持切换查看各源文件。“插件与服务”演示一个插件注册服务、拦截重复数据和调度采集。界面呈现插件的贡献和发生过的事。实际注册、消息处理、接收和调度留在内核与服务层。目录的“场景清单”从桌面使用情境和道衍的产品目标两边查找相关组件。它是验收时要试的操作，不能据此断言全套工作已跑通。每个分类的 API 表取自真实运行时导出及 TypeScript 声明。组件数按大写开头、返回 JSX 或 React 元素的公开导出计算。函数、常量等其他导出单列，类型专用导出可从声明文件取得。示例目录与运行时包独立。

在 `src/` 下按职责组织控件。每个分类用 `index.ts` 暴露公开接口，`Demo.tsx` 默认导出本地交互示例，使用说明放在同目录 Markdown 中。总入口在 `src/index.ts`，导航与搜索信息在 `catalog/collections.ts`。共享色板、排版、动效和基础行为来自 foundation。
