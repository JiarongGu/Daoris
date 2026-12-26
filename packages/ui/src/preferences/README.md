# 设置与扩展

SettingsDirectory 组织一组可搜索的设置，scopes 可以是用户、组织、项目或任意其他层级。每项 content 可以直接放已有表单。Preference 只按调用方提供的优先级呈现来源，override 为 undefined 时继承。恢复继承和手动把值调到与上层相同，是两件不同的事。它们画的都是 SettingsPart、SettingsRows 和 SettingsRow。

要一整页的设置，用 SettingsShell：`pages` 是各个分区，窄了页签横到正文上面，`waiting` 标出哪一区有事等人。`back` 是回到打开设置之前那个地方的按钮，`label` 写清回到哪里，它一直在最上面，窄窗里往下读时也看得到。回到哪里、怎样回去由宿主决定。里面用 SettingsPart 分段，SettingsRows 放一组，每条是 SettingsRow，一项里有好几条就用 SettingsEntry 就地展开。按下就生效的用 SettingsChoice 或开关，方向键只移动焦点，不会一路存过去。要写字的放进 SettingsDraft：`blocked` 把不能保存的原因写在按钮旁边，`conflict` 把别处改成的值摆出来，动过之后 Esc 不会丢掉内容。影响会留下的事用 SettingsConfirm 在原处再问一次。这些都不保存任何东西。

ChangeBar 将待提交项交回调用方。真正保存发生在宿主，失败时保留草稿，错误通过 error 或 children 回送。

ExtensionCatalog 可筛选任意贡献类型。插件可以作为服务自行注册、拦截、调度和接收消息，同时提供技能、连接器、驱动、HAL 实现、显示或其他能力。关闭某个显示与停止服务是两个独立动作。向 ExtensionCard 传 actions 和 onAction 决定操作。分项开关使用各自的 onChange。含 progress 的项可以提供取消或暂停，宿主确认前应保留此前状态。启用、安装、连接彼此独立。

宿主已有自己的搜索框时，把词从 `query` 传给 ExtensionCatalog 或 ServiceDesk，它们就不再画自己的那一个。ExtensionItem 还可以带：

- `toggle`：卡片头上的开关。按下只通知宿主，`on` 仍由宿主给。
- `notice`：展开与否都看得到的话，例如这次操作的结果。
- `terms`：不显示、但能被搜到的词。

操作带 `confirm` 时先在原处问一句，取消或按 Esc 后焦点回到原来的按钮。单独用这一排操作就用 ExtensionActions。要从别处定位到某张卡，用 `open` 和 `onOpenChange` 控制展开，用 `attributes` 给它加上宿主自己的标记。

ExtensionReview 呈现某个来源带来的候选扩展、会启动的程序和操作，候选沿用 ExtensionCard。针对整个来源的操作放进 `actions`。ExtensionVersions 分别接收当前运行内容与下次启动的内容。只有在宿主确认后才改运行版本。CapabilityRules 复用 Preference 的来源和恢复功能，每个工具可以有不同的选项。选项来自调用者，库不判断某个权限是否允许。改不了的一条用 `locked` 写明原因。

## 插件的服务

插件可以没有界面。它在消息的路上拦截、接收、旁听，也会在运行中给自己加位置。“装上”“启用”“在工作”是三件事，这一组把它们分开说。

```tsx
const log = useServiceLog(row.extensions);

<ServiceDesk plugins={row.extensions} log={log} events={records}
  actions={plugin => actionsFor(plugin)} onAction={(plugin, action) => press(plugin, action)} />
```

`row.extensions` 是道衍 `VIEWS` 里 `extensions` 那一行的内容，字段相同，可以原样传。内容没变就保持同一个引用。整套英文用 `<ServiceWordsProvider words={serviceEnglish}>`。

| 要做的事 | 用 |
| --- | --- |
| 整块检查台：找插件、看此刻、追变化、从问题走到那一处 | `ServiceDesk` |
| 装上、启用、在工作各到哪一步 | `PluginStages` |
| 一层此刻在做什么，或只要它站着的几处 | `ServiceLayer` `ServiceStands` |
| 需要留意的地方 | `ServiceFindings`，内容来自 `serviceFindings` |
| 一种消息会经过谁 | `KindRoutes`，内容来自 `kindRoutes` |
| 前后两份读数差在哪里 | `useServiceLog` 或 `compareServices`，用 `ServiceChanges` 显示 |
| 放进扩展目录 | `pluginItem(plugin)` 得到一张 `ExtensionCard` 的内容，作者、简介、操作由宿主补上 |

库只读交进来的读数。这些话要照实说：

- `now` 没有给，是没有人在看，或这一层没有办法观察。不要当成没有工作，也不要用上一份读数顶替。
- `inHand` 是这个服务自己拿着的。`waiting` 和 `had` 按整个接收组计算，同组别的成员办的也在内。
- 读数隔一会儿取一次。手上少了一件，不知道是放行、改写、拒绝还是退回。这些结论从运行记录里取，用 `events` 交进来，界面上标着“记录”。
- `had` 变小说明换了一次启动，起点会自动移到新的一份。别的情况要重新比，调用 `log.mark()`。
- `KindRoutes` 只有插件带来的服务。没有插件接收，不等于没有谁答复。几个拦截谁先谁后，读数里也没有。
- 读数之外才知道的问题，例如某段会话缺了驱动，用 `findings` 交进来，`what` 写 `"told"`。

定位由人按下才发生。读数自己更新时不滚动，也不抢焦点。`target` 指到插件、层、位置三级，`layerKey` 和 `standKey` 给出后两级的写法。

示例只改变内存里的数据，不读写本地配置。“插件与服务”那份组合示例里，`station.ts` 扮演宿主，写好每一步之后的读数和记录。它不是内核，也不能证明真实的拦截发生过。
