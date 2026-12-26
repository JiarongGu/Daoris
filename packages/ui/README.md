# 道衍组件库

一个独立的 React 19 组件库，只管显示：数据从属性进来，人做了什么从事件出去。不启动桌面，不连服务、账号或模型。文档的结构和 Markdown 的读法来自同一仓库的 `@daoris/documents`，它没有依赖，也不含 React。

颜色、字、间距、分层、命名、状态怎么定，见 [DESIGN.md](DESIGN.md)。加东西之前先看它的第五节，多半已经有了。

## 看和改

用 Node 26。在仓库根目录执行 `npm ci -w @daoris/ui`，只装这个库要的东西，不装桌面。然后在本目录：

|命令|做什么|
|---|---|
|`npm run dev`|打开 Storybook，地址是 `http://localhost:6006`。目录按原子、分子、组织、页面排，先看“原子/总页”和“分子/总页”。工具栏能切日夜、疏密、字号和中英文，属性表从类型里读|
|`npm test`|跑测试。每条故事都在无头浏览器里画一遍，写了 `play` 的按人的操作走一遍；取值、文案这类规矩和纯计算的测试在 `tests/`|
|`npm run typecheck`|检查库、故事和测试。在 tsc 之外多查一样：对象里有没有谁也不读的名字|
|`npm run storybook`|把 Storybook 写成静态网页，放在 `site/`|
|`npm run build`|生成 ES 模块、样式和类型声明到 `dist/`。先构建文档包：`npm run build -w @daoris/documents`|
|`npm run test:package`|构建后跑，按 NodeNext 规则检查成品的类型|

故事测试要一个无头浏览器，它放在主检出的 `_fixtures/browsers`，各份工作树共用，不用设环境变量。还没装时测试会说一句，照它在仓库根目录运行一次 `npm run browser -w @daoris/ui`；换了 Playwright 的版本才要再装。

打包用 `npm pack ./dist`。`dist/` 里有自己的清单、说明和许可，文档包也随在里面，装这一个压缩包就够了。本目录的清单指向源码，给同一仓库的程序用，不要直接在这里打包。

## 用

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

根上的 `data-theme` 取 `light` 或 `dark`，不写就跟随系统。语言和要换的说法用 `Foundation.WordsProvider` 给，不写是中文。每组也有自己的入口，如 `import { ExtensionCard } from "@daoris/ui/preferences"`，样式仍引 `@daoris/ui/style.css`。

## 目录

|在哪|是什么|
|---|---|
|`src/<组>/`|一组组件。`index.ts` 是公开的部分，`<组>.stories.tsx` 是故事，`behaviour.stories.tsx` 是按人的操作走的测试，`demo/` 是故事用的假数据和画面，同目录的 Markdown 是用法|
|`pages/overview/`|原子和分子的总页，和组织的行为测试|
|`pages/desk/`|“工作中的会话”，把组织摆成一屏，数据是假的。桌面窗口先放这个|
|`tests/`|不用浏览器的测试|
