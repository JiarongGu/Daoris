# 组件库盘点

2026-12-26 量的。只记录，还没动手改。第二次交付做完后，这份文件就删掉。

路径省去 `packages/ui/src/`。"省"是读过代码后的估计，已经扣掉要补的接线，没有试删过。写成"代码 / 样式"两个数。

## 一、现在有多少

|部分|行数|
|---|---|
|组件代码（含文案）|112,122|
|组件样式|27,432|
|各组自带的示例|17,611|
|目录页和组合示例|3,942|
|说明文档|4,238|

逐字抄的只有 0.24%。大头是两件事：

1. **一半代码没人用。** 旧页面的成品里，839 个组件有 527 个没出现。对应 57,518 行代码和 9,713 行样式。名单在第六节。
2. **同一件事各组各写了一遍。** 合并后大约少 6,000 行代码、3,700 行样式，见第二节。

先定没人用的去留，再合并。要合并的重复有不少就在没人用的组里，先合并再删等于白做。

## 二、同一件事写了几遍

按省得多少排。一件事在几张表里都出现的只算一次。

|同一件事|现在在哪|差在哪|留哪一个|省|
|---|---|---|---|---|
|讨论与批注|`workspace/{Discussion,AnnotatedText,discussionModel}`，`documents/annotate`|找回原文、边注排位、回复串各写一遍。workspace 只认纯文字|documents：能跨段，按前后文找回。要补 @ 人、整段批注|700 / 310|
|给智能体的撰写框|`forms/compose` 和它的附件条，`prompt/composer`，`artifacts/revise/Ask`|排队、停止、历史、引用、附件都重做|prompt：正在用。要补加粗和列表、附件上传|430 / 85|
|菜单（10 份）|artifacts、context、conversation、data、developer、files、media、workspace、documents 各一份，`navigation/overlay/Menu`|按键已经共用，条目、画法、触发按钮各写一遍|navigation：功能最全。它先要补四样，见表下|480 / 380|
|提醒收件箱|`workspace/Inbox`，`operations/alerts`|workspace 多查找、多选、按天分段，中文写死|operations 的 AlertCenter|260 / 280|
|版本历史|`files/VersionHistory`，`artifacts/artifact/Versions`|files 多按天分段、收起自动保存、任选两版比，中文写死|artifacts：有中英文，会报错。要补上述几样|210 / 185|
|目录树|`navigation/collections/Tree`，`files/FolderTree`|展开、键盘、改名、懒加载各写一遍|navigation 的 Tree：有虚拟滚动。要补系统拖入和拒收原因|180 / 95|
|选人|`workspace/AssigneePicker`，`prompt/pickers/RecipientPicker`|前者能远程查找、限人数|prompt：正在用|190 / 150|
|复核结论|`workspace/Review`，`operations/quality`|前者能写自己的意见、看往轮|operations 的 ReviewGate：认版本|170 / 120|
|对话旁边栏|`conversation/details`，`context/rail`|前者多断线重连|context 的 rail：正在用|160 / 75|
|对话框|`artifacts/core/overlay`，`context/parts/dialog`，`forms/core/dialog`|外形几乎一样|navigation 的 Dialog。要补"没保存先问"|155 / 140|
|拖动与边缘滚动（7 份）|navigation、calendar、data、workspace、files 两处、forms|触摸长按有 240、260、350 毫秒三种|navigation 的 `beginDrag`。要补触摸长按|150 / 0|
|拖分隔线（6 份）|navigation、artifacts、files 两处、developer、data|键盘和取消各不相同|navigation 的 ResizeEdge：能取消，键盘最全|145 / 35|
|列表重排（7 份）|forms、identity、context、workspace、prompt、files、artifacts|两处用浏览器原生拖放，触屏不能用|forms 的 `useReorder`，挪到 foundation|140 / 25|
|就地改名（7 份）|forms、files 两处、artifacts、navigation、workspace、conversation|保存和放弃的规矩各不相同|forms 的 InlineEdit|120 / 40|
|成员与手头的活|`conversation/team`，`workspace/Workload`，`operations/crew`|画法不同|operations 的 CrewLine：正在用|105 / 65|
|搜索框（7 份）|forms、artifacts、context、data、files、media、workspace|拼音打到一半，有的已经开始筛|forms 的 SearchField|95 / 120|
|上下文占用|`prompt/attach/ContextMeter`，`context/window/gauge`|前者画成圆环|context 的 gauge：正在用|90 / 23|
|撤销提示|`files/OperationHistory`，`workspace/internal/Feedback`，`foundation/toast`|前两份有倒计时圈|foundation 的 toast|90 / 105|
|交给谁、带什么|`conversation/handoff`，`context/window/handover`，`operations/switching/switch`|是否算容量|operations 的 SwitchDialog|90 / 35|
|虚拟滚动（4 份）|navigation、developer、data、forms|量行高的办法不同|developer 的，换掉 navigation 和 forms。data 的先不动，要拿十万行表格实测|90 / 0|
|许可与提问|`conversation/{permission,question}`，`prompt/request`|数据相同，正文画了两套，都在用|prompt 的正文，下沉共用|85 / 30|
|设置页|`preferences/settings`，`preferences/{rows,shell,draft}`|同一个目录里两代|后一代：正在用|85 / 18|
|活动记录|`data/timeline/Timeline`，`workspace/Timeline`|workspace 多"原来→现在"|data|80 / 68|
|头像加名字|workspace、conversation、operations、context、artifacts、files 各一份|数据类型不同|conversation 的 ParticipantMark，下沉到 foundation|80 / 70|
|标出命中的字（9 份）|foundation 和八个组|有的只标第一处，全角半角规矩不一|foundation 的 Highlight，加"按区段标"|75 / 12|
|分段选择|八个组是薄壳，样式各抄一份；calendar 和主题开关自己写了行为|只有尺寸不同|foundation 的 Segments，加一份样式|50 / 260|
|其余二十多件|勾选、输入框、单选、通知条、空白页、骨架、数字、开关、选择模型、路径、文字差异、评论框、引用、代码块、查找条、额度条、设备配对等|多半只有样子不同|基础件归 foundation 和 forms，内容件归 documents 和 developer|约 1,500 / 1,000|
|**合计**||||**约 6,000 / 3,700**|

navigation 的菜单要先补四样，才能替下别的：

- 窗口不在前面时收起。
- 右键菜单在下面的内容滚动时收起。
- 停用项走得到，看得到原因。
- 点击不冒到外面可点的行上。

前两样本来就是[定过的规矩](../../docs/rebuild/214-one-way-to-float.md)，它现在没做到，浮层的检查也没覆盖到它。

**名字像，但不该合并：**

- 三个冲突：文件重名、说法矛盾、代码合并标记，是三件事。三个都要改名。
- 三个 Timeline：calendar 是可改的排期，SpanTimeline 是耗时。calendar 的要改名。
- 两个 Waveform：一个录音，一个回放。
- 三种缩放：图片、分页、无限画布，坐标不同。
- 两个大列表：FileView 三种布局共用一套选择和拖放，DataTable 是真表格。

### 自己写的四个引擎

|引擎|行数|换现成库能少|会丢什么|建议|
|---|---|---|---|---|
|代码高亮|约 980|900（shiki）|逐行同步着色、日志着色、零依赖|先不换|
|终端|约 1,960|900 到 1,100（xterm）|按组收起、只看错误、对话内查找|先不换，除非要跑全屏的终端程序|
|富文本编辑器|约 2,900|2,000（tiptap）|现有内容格式|旧页面没用它，先定要不要|
|画布|约 5,200|1,500 到 2,000（React Flow）|吸附、键盘连线、整套改动模型|旧页面没用它，先定要不要|

## 三、哪些代码不是显示

好的一面：组件里没有任何厂商名字，没有接口地址，没有定时任务。

该拿出去的约 720 行，另有附件上传 370 行和两处小的。"宿主"指用这个库的程序。

|在哪|做了什么|挪去哪|行数|
|---|---|---|---|
|`forms/attach/store.ts`|上传队列、并发、中止、重试|宿主|370|
|`artifacts/browser/bridge.ts`|往网页里注入脚本，定安全策略|Electron 主进程或预加载|158|
|`outputs/core/conversation.tsx`|从工具调用推出产出，合并改动|单独的无 React 模块，画法留下|120|
|`media/core/peaks.ts`|自己发网络请求取音频再解码|请求归宿主，解码留下|97|
|`preferences/services/{changes,model}.ts`|比两次读数攒日志，关页就丢；挑故障|宿主|80|
|`operations/core/schedule.ts`|推算下次什么时候运行|宿主给时刻|70|
|`operations/core/limits.ts`|预测额度用完，按余量给账号排序，过八成算紧张|宿主|52|
|`operations/core/{crew,loops,lifecycle,carry}.ts`|谁顶替、是否原地打转、各状态能按什么、丢下什么|宿主|139|
|`context/window/budget.tsx`|分配上下文预算|宿主|30|
|`companion/core/link.ts`|造和读会话链接|无 React 模块|30|
|`operations/quality`、`workspace/reviewModel.ts`|复核算不算通过|宿主|26|
|`data/table/csv.ts`|自己生成文件并触发下载|生成留下，下载归宿主|约 15|
|零散几处|七成胜率算可推广、估词元、猜压缩后剩 12%、界面倒数到点就通知重试、直接开网址|宿主|约 16|

两处已经打架：额度告警线在 `operations/limits/limits.tsx:218` 是八成和九成二，在 `prompt/pickers/AccountPicker.tsx:27` 是八成和十成。

留下的：`foundation/theme.tsx` 把日夜记在 localStorage，给了键名才记。二维码、权限范围和"选了这个模型档位会怎样"是为显示而算。

## 四、写法有哪几种不一致

统一成什么样写在 [DESIGN.md](DESIGN.md)，这里只记现状。

|方面|现状|统一成|
|---|---|---|
|颜色语气|`tone` 在 13 个组里有 30 来种取值。同名类型 `Tone` 定义了 4 遍，其中一遍含义不同|foundation 的六种|
|样子|`variant`、`look`、`appearance`、`kind`、`layout` 混着用|`variant`；排法用 `layout`|
|尺寸|三套：`sm md lg`、`small medium large`、`xs` 到 `lg`|`xs sm md lg`|
|疏密|两套：`comfortable compact`、`compact cozy roomy`|前一套|
|进行中|`busy` 28 处、`loading` 27 处、`pending` 3 处，另有 `status`、`state`、`phase`|动作进行中用 `busy`，内容没到用 `loading`|
|出错|`error` 32 处、`problem` 16 处|`error`|
|运行状态|foundation 八种，conversation 八种，画布、账号另有几套|foundation 的八种|
|旁白|`note`、`description`、`hint`、`help`、`detail`|`description`；悬停才出现的用 `hint`|
|放按钮的位置|`actions` 54 处、`acts` 6 处、`action` 9 处|`actions`|
|前后左右|`lead leading start before` 和 `trailing end after extra aside`|`start` 和 `end`|
|开合|`open expanded collapsed opened`|`open`|
|选中|`selected current active picked chosen checked`，画面标记还有 `data-on`|选中用 `selected`，正在看的用 `current`，勾选用 `checked`|
|事件|484 种名字。值变了：`onChange` 104 处、`onValueChange` 34 处。选中变了有四种写法。`operations` 和 `identity` 把所有事装进一个 `onEvent`|见 DESIGN.md|
|套样式|839 个组件只有 319 个收 `className`，Outputs 和 Operations 一个都不收|全部收|
|说明|7,260 个属性里 4,892 个没有一句说明|名字说不清的才写|
|文案|16 个组各有一套提供者。calendar、files、workspace、canvas 等把中文写死在代码里，约 2,300 处|一个提供者，按组分表|
|文件名|13 个组以大写开头为主，7 个组小写连字符，一个组各半|组件文件用大写开头|
|单位|conversation 用 rem（917 处），其余用 px|px，字号随 `--du-scale`|

### 取值绕过了变量

`tokens.css` 已经是像样的一处来源，颜色几乎都从它取（4,945 处对 72 处）。其余的没有：

|取什么|从变量取|写死|说明|
|---|---|---|---|
|颜色|4,945|72|多半是盖在图片上的暗底。还有更早一版暖色调的残留，如 `#21201c`、`#faf7f1`。高对比模式那一段也还是暖色|
|字号|1,364|143||
|间距|1,014|3,194|写死的数里约六成正好等于某个变量，可以直接换，画面不变。其余最多的是 10、5、7、14、3、9 像素|
|圆角|761|420|最多的是 2、3、8、5 像素|
|行高|56|352|变量只有三档，不够用。最多的是 1.5、1.4、1.6|
|时长|341|189|关键帧动画 114 个，淡入、浮起、呼吸各组各写|
|字重|416|131|几乎都等于已有变量，可以直接换|
|图标大小|||从 9 到 34 像素有 18 种|
|断点|||按宽度分的写法 90 来种|

另有 478 处写成"变量，后面再抄一份数值"，files 一个组占 316 处。变量改了，这些后备值不会跟着改。

## 五、示例页换 Storybook

**建议换。** 在另一份克隆里试过：Storybook 11.1 直接用现有的 Vite 和 React 版本，21 组示例各写 4 行就全部显示出来，构建不到 10 秒。

|部分|行数|换了之后|
|---|---|---|
|目录外壳（页面、搜索、接口表、单文件打包）|559|不用自己写。属性表由 Storybook 从类型里读|
|示例的外壳|1,022|不用|
|示例样式|1,421|约留四百|
|场景清单|82|不用|
|五个组合示例|2,993|留"工作中的会话"一个（1,010），其余四个删|
|示例画面、数据、模拟宿主|15,168|留着，先原样挂进去|
|浮层验收场景|310|变成故事，由测试去跑|

合起来约少 4,500 行，其中 2,000 行来自少留四个组合示例。

更大的好处不在行数：每个状态有自己的地址，截图比对和行为测试都从同一批故事里跑，不用再维护一套自写的浏览器驱动。

要说清的一点：换工具不会让一万多行示例画面自己变少。它们随组件合并和取舍一起减。

## 六、没人用的组件

"没人用"指旧页面的成品里没有它的代码，也没有被用到的组件引用它。这不等于该删，由主人定。

|组|公开组件|没人用|是哪些|
|---|---|---|---|
|Foundation|73|23|Aspect Banner ButtonGroup Card Center ConfirmButton Container DisclosureGroup Divider Heading HoldButton Pending ScrollArea Section Shimmer SkipLink Spacer Stat ThemeProvider ThemeScope ThemeSwitch ToastProvider TypingDots|
|Forms|48|31|AttachmentEditor AttachmentPreview AttachmentTray Cascader Chips ColorField Composer ConditionEditor Form FormBar FormField FormIssues FormList ImageEditor InlineEdit InputGroup KeyValueEditor PasswordField PinField RangeSlider RichEditor RichText RichToolbar SelectableList SelectionBar ShortcutField Slider TokenField TransferList TreeList TreeSelect|
|Navigation|51|33|CommandPalette CommandProvider CommandScope ConfirmDialog ContextMenu Dock Drawer HistoryButtons HoverCard MenuCommand MenuSection Outline Pagination Popover ShortcutDialog ShortcutList ShortcutRecorder Sidebar SidebarAction SidebarItem SidebarSection Split SplitPanel StatusBar StatusItem Steps TabList TabPanel Tabs TitleBar Toolbar Tree Workspace|
|Conversation|50|10|BackgroundCard ChangesCard ConversationDetails ConversationDetailsButton DetailCard EnvironmentCard HandoffForm HandoffTrail MinimizedPanels TeamPanel|
|Workspace|25|25|整组|
|Calendar|25|25|整组|
|Files|22|21|AssetBoard ConflictResolver DropZone FileDetails FileLabel FileName FilePicker FileShell FileThumb FileToolbar FileView FolderTree NameField OperationHistory PathBar SelectionBar StorageMeter TransferQueue TransferSummary UndoNotice VersionHistory|
|Documents|40|29|BackToTop CommentComposer CommentPanel CommentThread DocumentCompare DocumentHeader DocumentNotice DocumentReader DocumentSkeleton DocumentState FindBar FindResults HighlightSwatches MarginNotes Outline OutlineRail PageJump PageThumbnails PageViewer PagedArticle Prose ReadingProgress ReadingSettings RevisionBar RevisionCard SelectionToolbar SuggestionComposer TextDiff ZoomControl|
|Developer|26|11|CodeGroup CodeText CommandCard CommentComposer ConflictView FileLink InlineDiff PathLabel ProblemList StackTrace TerminalSession|
|Media|22|18|Album AssetCard AssetPreview AudioPlayer CaptionLayer Compare Filmstrip Lightbox MarkerList PlayButton RateMenu SeekBar SkipButton TimeReadout Transcript VideoPlayer VolumeControl Waveform|
|Canvas|18|18|整组|
|Data|46|23|BarCell BulkBar DataPager DataTableTools DataWordsProvider DetailPane DonutChart DrillStage DrillTrail FacetList FilterBar Freshness FunnelChart PeriodPicker RangeHistogram RollingNumber ScatterChart StatusCell TagsCell Timeline TitleCell Treemap ViewTabs|
|Prompt|77|13|AccountPicker ActivityWords DeliveryReceipt DeliveryTrail DraftView FollowUps IntentSwitch LimitNotice ModelPicker QuestionRequest RunReadout StarterPrompts TaskFields|
|Context|66|57|Citation ClaimList CompactionMark CompactionPanel ConflictResolver ContextBudget ContextFlow ContextInventory ContextMap ContinuityBrief ContinuityTimeline DecisionCard DecisionLog DecisionNotice GuidanceComposer HandoverPreview InstructionEditor InstructionStack KnowledgeCapacity KnowledgeDetail KnowledgeLibrary KnowledgeNoteDialog KnowledgeProbe MemoryCard MemoryControls MemoryImpact MemoryImportDialog MemoryLibrary MemoryNotice MemoryReview MemorySummary MethodTrials ProjectAccess ProjectCard ProjectConversations ProjectDialog ProjectHeader ProjectLibrary ProjectMark ProjectPicker ProvenanceTrail RecallSearch RepeatQuestion RepositoryMap ResearchPlanEditor ResearchProgress ResearchQuestions ResearchReport ResearchSetup RevisionHistory ScopeTag SelfRuleReview SourceCard SourceList SourceMark StandingAnswers TextDiff|
|Artifacts|60|60|整组|
|Outputs|23|1|OutputExcerpt|
|Operations|53|46|AccountCard AlertBell AlertCenter AlertRow BackgroundList BackgroundRow BackgroundTray BatonTrack CarryList CheckpointList CrewBoard GiveBackDialog LimitBoard LimitNotice LinkBanner LoopNotice MoveDialog OperationsCenter OutcomeStrip OutputTail PairingCard PhaseMark PhaseTag PlaceChip PlaceList PlacePicker RecoveryPanel RemotePanel RepairRounds ResourcePanel ReviewGate RuleField RunControls RunCounts RunHeader RunList RunNotice RunRow ScheduleEditor ScheduleList ScheduleRow SetupProgress StageTrack SwitchDialog TakeoverBar UpcomingRuns|
|Identity|49|48|AccessHistory AccessProvider AccountDetail AccountList AccountRules BrowserWait ConfigFields ConnectAccount ConnectDialog ConnectionCheck ConnectorSettings ConnectorSetup ConsentPanel CredentialList DangerZone DeviceCode DeviceList DeviceMark FormDialog Handle IdentityList IdentityMark IdentitySwitcher LinkStatus LinkedMethods ManagedMark MemberList MethodPicker Pairing PairsField PlacePicker ProblemText ProfileCard ProviderPicker QrCode ReconnectList ReconnectNotice ScopePicker ScopeSummary SecretField SecretOnce SetupChecklist SetupFlow SignIn SignInDialog StartPage TimeLeft ToolAccess|
|Companion|28|28|整组|
|Displays|10|4|DisplaySlot DisplayStrip DisplayTabs DisplayValue|
|Preferences|27|3|ChangeBar ExtensionVersions SettingsDirectory|
|**合计**|**839**|**527**||

五个组整组没人用，连示例和说明一起：

|组|是什么|行数|
|---|---|---|
|artifacts|网页预览、产物版本、演示文稿、分享导出|9,526|
|workspace|看板、投票、指派、收件箱，按多人协作设计|8,364|
|calendar|日历、排期、农历、周期规则。旧页面只借用了它的时区表|7,697|
|canvas|无限画布、思维导图|6,620|
|companion|桌面小窗、截屏取材、托盘|4,271|

## 七、从多少到多少

库现在 165,530 行，不算依赖锁。

|做法|做完约剩|少|
|---|---|---|
|一个组件都不删，只合并、换 Storybook、把不是显示的拿出去|150,000|约 9%|
|再删 workspace、calendar、canvas、companion 四组|127,000|约 23%|
|没人用的全删|87,000|约 47%|

后两行已经扣掉重复计算：删掉的组里那些重复不用再合并。
