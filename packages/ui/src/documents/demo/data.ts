import { anchorAt, anchorOf, indexContent, parseMarkdown, type Annotation, type DocumentContent, type Person, type Revision, type Source, type TextAnchor } from "../index.ts";

/* 一篇编出来的店务文稿。人名、店名、数字和资料都是示例。 */

export const text = `书店在这条街上开了十九年，租约到明年三月为止。房东愿意续，条件是涨三成。我们算过账，也去看过六处铺面，倾向于搬到新街口的老粮站。这份文稿把理由、花费和步骤写在一起，请大家在旁边直接提意见。

## 为什么要搬 {#why}

老店有两个绕不开的难处。一是租金：涨价之后，房租会占到流水的四分之一以上，而独立书店通常要把这一项压在一成半以内[@rent]。二是位置：地铁改线以后，门前的人流少了近四成[^flow]，周末也没有完全恢复。

> 书店卖的不只是书，还有让人愿意多待一会儿的理由。
> —— 店里的留言本，第七册

留下来并不是没有办法，但每一种都要放弃更重要的东西：

1. **缩小店面**：把二楼退掉，活动和旧书就没有地方放。
2. **增加文创**：毛利高一些，可店会慢慢变成另一种店。
3. **延长营业**：晚上多开三小时，人手要再添两位。

## 新址看中了什么 {#place}

老粮站建于一九五八年，砖墙木架，层高五米二。空了六年，屋顶完好，地面有返潮。它离地铁站三百五十米，隔壁是小学，对面是菜市场，一天里总有人经过[@granary; @street]。

![老粮站的正面，左侧是装卸口](front.svg "图一　老粮站正面。左侧的装卸口打算改成童书区的入口。")

### 三处铺面放在一起比 {#table}

| 铺面 | 面积 | 预计月流水 | 月租 | 占流水 | 离地铁 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 老店（续租） | 180 ㎡ | ¥118,000 | ¥29,900 | 25.3% | 900 米 |
| **新街口老粮站** | 210 ㎡ | ¥142,000 | ¥18,600 | 13.1% | 350 米 |
| 文庙东巷 | 140 ㎡ | ¥104,000 | ¥16,200 | 15.6% | 620 米 |

占流水的比例是最要紧的一栏，算法很简单：

$$
房租占比 = 月租 ÷ 月流水 = 18600 ÷ 142000 ≈ 13.1%
$$

### 还没有把握的地方 {#risk}

> [!WARNING] 加固要先做
> 东墙有一道旧裂缝，结构师建议先加固再进场。报告出来之前，其余工程都不要签合同。

> [!TIP]- 看过但放弃的四处
> - 河边仓库：汛期进不了货车。
> - 百货三楼：晚上九点闭店，活动做不了。
> - 旧邮局：产权没有理清。
> - 大学南门：==暑假和寒假几乎没有人==。

## 要花多少钱 {#budget}

| 项目 | 预算 | 说明 |
| --- | ---: | --- |
| 结构加固与防潮 | ¥62,000 | 以检测报告为准 |
| 灯光与电路 | ¥35,000 | 阅读区要避开眩光 |
| 书架移装 | ¥28,000 | 旧架能用八成 |
| 搬运与仓储 | ¥14,000 | 含两周过渡仓 |
| 预留 | ¥21,000 | 只用在意外上 |
| **合计** | **¥160,000** | |

搬书是最花力气的一项。按书架粗算箱子，用不着一本一本数：

~~~python:boxes.py
shelves = {"文学": 14, "历史": 9, "童书": 11, "旧书": 22}
books_per_shelf = 240
books_per_box = 40

boxes = {name: count * books_per_shelf // books_per_box
         for name, count in shelves.items()}

for name, count in boxes.items():
    print(f"{name}\\t{count} 箱")
print(f"合计\\t{sum(boxes.values())} 箱")   # 336 箱
~~~

## 怎么搬 {#steps}

老店不提前关门。先把旧书和库存分三个晚上运走，最后一个周末搬主书架，周一就在新店开门[^close]。

- [x] 量六处铺面的尺寸和层高
- [x] 和老粮站的产权方谈妥租期
- [ ] 拿到结构检测报告
- [ ] 定下童书区的入口
- [ ] 给老读者寄一张手绘地图

### 告诉老读者 {#readers}

店里登记过的读者有两千三百多位。我们打算寄明信片，而不是群发短信：一面印新店的正门，一面手写一句话。写不完的部分，请常来的读者帮忙。

<details>
<summary>明信片背面的三种写法</summary>

- 书都搬过去了，猫也是。
- 从地铁口出来，闻到炒栗子就到了。
- 你留在二楼窗边的那把伞，我们带着。

</details>

## 希望大家先回答的三件事 {#ask}

1. 童书区放在装卸口，家长能不能接受那段坡道？
2. 旧书要不要全部带走，还是先清一次？
3. 开业那天办活动，还是安安静静开门？

回复到下周五为止。没有异议的部分，我们就照这份文稿去做。

[^flow]: 今年五月连续两周在门口计数，工作日平均每小时 212 人次，去年同期是 348 人次。
[^close]: 只有搬主书架的周六、周日两天不营业，会提前三周贴出告示。
`;

const drawing = (width: number, height: number, body: string) =>
  `data:image/svg+xml,${encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${width} ${height}" width="${width}" height="${height}">${body}</svg>`)}`;

const windows = [150, 250, 430, 530].map((x) => `<rect x="${x}" y="170" width="56" height="84" rx="28" fill="#4c4a44"/><path d="M${x + 28} 170v84M${x} 214h56" stroke="#d8b98f" stroke-width="3"/>`).join("");
const front = drawing(720, 380, `
  <rect width="720" height="380" fill="#efe6d6"/><circle cx="604" cy="78" r="30" fill="#e2a27f"/>
  <path d="M60 300h600v-150l-300-92-300 92z" fill="#c98a68"/><path d="M40 156 360 54l320 102-10 14-310-96-310 96z" fill="#6d5647"/>
  ${windows}<rect x="326" y="186" width="68" height="114" fill="#3f3a34"/><path d="M360 186v114" stroke="#c98a68" stroke-width="3"/>
  <rect x="66" y="232" width="62" height="68" fill="#3f3a34"/><path d="M128 300h-90l28-18h62z" fill="#a9a294"/>
  <rect y="300" width="720" height="80" fill="#cfc6b3"/><path d="M0 330h720" stroke="#b9ae98" stroke-width="2" stroke-dasharray="22 16"/>`);

/** 图片存在内存里，读完 Markdown 再换上地址。 */
const pictured = (content: DocumentContent): DocumentContent => ({
  ...content,
  blocks: content.blocks.map((block) => (block.type === "figure" && block.src === "front.svg" ? { ...block, src: front, width: 720, height: 380 } : block)),
});

export const article = pictured(parseMarkdown(text));

/** 一周后的新版。有几段改了，批注仍要找得到各自的原文。 */
export const laterText = text
  .replace("门前的人流少了近四成[^flow]，周末也没有完全恢复。", "整条街都冷清了一些。以我们自己的计数，门前的人流少了近四成[^flow]，周末也没有完全恢复，入夏之后略有回升。")
  .replace("3. **延长营业**：晚上多开三小时，人手要再添两位。\n", "")
  .replace("| 预留 | ¥21,000 | 只用在意外上 |\n| **合计** | **¥160,000** | |", "| 无障碍坡道 | ¥9,000 | 装卸口改造时一起做 |\n| 预留 | ¥21,000 | 只用在意外上 |\n| **合计** | **¥169,000** | |")
  .replace("- [ ] 拿到结构检测报告", "- [x] 拿到结构检测报告")
  .replace("回复到下周五为止。", "已经收到二十六条回复，这一版改了其中九条。");
export const later = pictured(parseMarkdown(laterText));

export const sources: Source[] = [
  { id: "rent", title: "小型书店的房租与流水：四十家店的一年", origin: "示例资料库", authors: ["许闻", "贺一平"], date: "2025 年 4 月", href: "https://example.com/rent", excerpt: "房租占流水低于一成半的店，三年后仍在营业的超过八成；高于两成的，不到一半。" },
  { id: "granary", title: "新街口老粮站建筑勘察记录", origin: "店务文件夹", authors: ["苏砚"], date: "2025 年 9 月", excerpt: "砖木结构，屋架完好，东墙有一道旧裂缝，需请结构师复核。" },
  { id: "street", title: "新街口步行人流抽样", origin: "示例统计站", date: "2025 年 6 月", href: "https://example.com/street", excerpt: "放学与买菜两个时段最集中，周末全天平稳。" },
];

export const me: Person = { id: "lin", name: "林舟", role: "店长" };
const zhou: Person = { id: "zhou", name: "周禾", role: "账目" };
const su: Person = { id: "su", name: "苏砚", role: "活动" };
export const helper: Person = { id: "helper", name: "审稿助手", kind: "agent" };
export const authors = [me, su];
export const people = [me, zhou, su, helper];

const index = indexContent(article);
export const ago = (minutes: number) => Date.now() - minutes * 60_000;

/** 按原话钉住一段。找不到的照样留着，界面会说明原文已改动。 */
const pin = (quote: string): TextAnchor => anchorOf(index, quote) ?? { start: { block: "", offset: 0 }, end: { block: "", offset: 0 }, quote };
/** 钉在某句话后面，用来插入。 */
const after = (quote: string): TextAnchor => {
  const at = index.text.indexOf(quote) + quote.length;
  return anchorAt(index, at, at) ?? pin("");
};

export const annotations: Annotation[] = [
  {
    id: "note-flow", anchor: pin("门前的人流少了近四成"), author: zhou, at: ago(2900), tone: "yellow",
    comments: [
      { id: "c1", author: zhou, at: ago(2900), text: "这是五月的数。暑假会不会好一些？只看两周，说服力不太够。" },
      { id: "c2", author: helper, at: ago(2880), text: "门口计数从三月起就有。把**三月到八月**放在一起，降幅在 34% 到 41% 之间。" },
      { id: "c3", author: me, at: ago(1500), text: "那就写成区间，脚注里把六个月都列出来。" },
      { id: "c4", author: zhou, at: ago(1460), text: "可以，我来补。@审稿助手 帮我把三月的数也找出来。" },
    ],
  },
  { id: "note-stay", anchor: pin("让人愿意多待一会儿的理由"), author: me, at: ago(2600), tone: "green" },
  {
    id: "note-door", anchor: pin("左侧的装卸口打算改成童书区的入口"), author: su, at: ago(700), tone: "blue",
    comments: [{ id: "c5", author: su, at: ago(700), text: "推婴儿车的家长最在意坡道。要改就一次做到位，**坡度不超过 1:12**。" }],
  },
  {
    id: "note-spare", anchor: pin("只用在意外上"), author: me, at: ago(60), tone: "pink",
    comments: [{ id: "c6", author: me, at: ago(60), text: "预留的钱谁来批，也要写清楚。", state: "failed" }],
  },
  {
    id: "note-hours", anchor: pin("晚上多开三小时"), author: su, at: ago(4000), tone: "purple", resolved: { by: me, at: ago(3000) },
    comments: [{ id: "c7", author: su, at: ago(4000), text: "两位够吗？周末还有活动。" }, { id: "c8", author: me, at: ago(3100), text: "这一条已经不考虑了，先放着。" }],
  },
  {
    id: "note-lost", anchor: pin("老店的招牌留在原处"), author: zhou, at: ago(5200),
    comments: [{ id: "c9", author: zhou, at: ago(5200), text: "招牌是老读者捐的，最好带走。" }],
  },
];

export const revisions: Revision[] = [
  { id: "edit-open", anchor: pin("我们算过账，也去看过六处铺面，倾向于搬到新街口的老粮站"), insert: "算过账、看过六处铺面之后，我们倾向于搬到新街口的老粮站", author: helper, at: ago(90), reason: "两个“过”连着读有些拖，合成一句。" },
  { id: "edit-most", anchor: pin("通常要把这一项压在一成半以内"), insert: "多半要把这一项压在一成半以内", author: helper, at: ago(88), reason: "资料讲的是比例，没有说每家店都这样。" },
  { id: "edit-slow", anchor: pin("慢慢"), insert: "", author: su, at: ago(70) },
  { id: "edit-year", anchor: after("空了六年"), insert: "，一直有人看管", author: su, at: ago(66), reason: "产权方特意提过，说明不是荒废。" },
  { id: "edit-card", anchor: pin("而不是群发短信"), insert: "不群发短信", author: helper, at: ago(40) },
  { id: "edit-date", anchor: pin("回复到下周五为止"), insert: "请在下周五之前回复", author: me, at: ago(12), reason: "语气更像在请人帮忙。" },
];
