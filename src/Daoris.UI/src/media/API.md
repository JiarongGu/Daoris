# 媒体组件

图片、相册、灯箱、缩放、裁剪、对比、波形、音视频播放、标记、字幕和素材预览。只依赖 React、foundation，以及 files 里认文件类型的那一份。

```tsx
import { Media } from "@daoris/ui";
import "@daoris/ui/style.css";

<Media.AudioPlayer src={url} title="采访录音" peaks="auto" />
```

每个参数的说明写在类型上，画廊的“公开接口”页会列出来。这里讲怎么选、怎么拼，和用之前要知道的事。

## 选哪一个

| 要做的事 | 用 |
| --- | --- |
| 放一张图 | `Picture` |
| 放一批图，能点开、能多选 | `Album` |
| 全窗看图，前后翻 | `Lightbox`，单独的小图条是 `Filmstrip` |
| 在页面里细看一张图 | `ZoomPane` |
| 裁剪、转向、校正倾斜 | `Cropper`，只要结果用 `renderCrop` |
| 两张图对照 | `Compare` |
| 听一段声音 | `AudioPlayer`，会话里的语音用 `layout="compact"` |
| 看一段视频，或代码画的动画 | `VideoPlayer` |
| 看字幕全文、查找、修改 | `Transcript` |
| 在时间轴上留话 | `MarkerList` |
| 素材列表里的一项，和它的预览 | `AssetCard`、`AssetPreview` |
| 自己拼播放器 | `Waveform`、`SeekBar`、`PlayButton`、`SkipButton`、`VolumeControl`、`RateMenu`、`TimeReadout`、`CaptionLayer` |

## 播放机

`useMediaDeck()` 建一台播放机。把同一台交给几个组件，它们就同步。

```tsx
const deck = Media.useMediaDeck();

<Media.VideoPlayer deck={deck} src={url} title="样片" tracks={tracks} />
<Media.Transcript deck={deck} cues={tracks[0].cues} />
<Media.MarkerList deck={deck} markers={markers} onChange={setMarkers} />
```

- 一台播放机同时只接一个播放器。
- 默认同一页只响一个，开始放这个，别的会暂停。要同时响，用 `useMediaDeck({ exclusive: false })`。
- 自己写部件时，`useDeckState` 读播放、总长、音量这些不常变的值；`useDeckTime` 每帧更新；`useDeckPick(deck, 函数)` 只在算出的值变了时重画。
- 不用播放机也行：`Waveform`、`SeekBar`、`Transcript`、`MarkerList`、`CaptionLayer` 都能直接收 `time`。

## 键盘

| 在哪里 | 按键 |
| --- | --- |
| 看图 | `+` `-` 缩放，`0` 适合窗口，`1` 原始大小，`R` 向右转，`Shift R` 向左转，放大后方向键移动 |
| 灯箱 | 看图的全部，另加左右翻页，`Home` `End` 首尾，`I` 详细信息，`Esc` 关闭 |
| 相册 | 方向键走动，回车打开，空格勾选，`Shift` 加方向键连选，`Ctrl A` 全选，`Esc` 取消选择 |
| 裁剪框和把手 | 方向键一个像素，`Shift` 十个 |
| 对比的分界线 | 左右 2%，`Shift` 10%，`Home` `End` 到两头 |
| 播放器 | 空格或 `K` 播放，`J` `L` 十秒，左右五秒，上下音量，`M` 静音，`,` `.` 速度，`F` 全屏，`C` 字幕，`N` 标记 |
| 波形和进度条 | 左右五秒，`Shift` 一秒，`PageUp` `PageDown` 十分之一，`Home` `End` 首尾 |
| 波形 | `+` `-` 放大缩小，`[` `]` 定选段的头尾，`Esc` 取消选段 |
| 波形上的标记 | `Alt` 加左右 0.1 秒，再加 `Shift` 一秒 |
| 字幕稿查找框 | 回车下一处，`Shift` 回车上一处，`Esc` 清空 |

播放器的快捷键只在焦点位于播放器内时有效，正在打字的地方不会被抢走。

## 状态

- **还没准备好**：`src` 不给。图片、播放器都会保持等待的样子；`Picture` 可以带 `progress`。
- **坏了**：各组件自己说明并给出重试。
- **空**：`Album`、`Transcript`、`MarkerList`、`AssetPreview` 都有默认的一句话，用 `empty` 替换。
- **素材**：`status` 取 `ready`、`loading`、`uploading`、`failed`、`missing`，`problem` 写给人看的原因。

## 用之前要知道

- `ZoomPane` 占满父元素的高，请给它或父元素一个高度。换成另一张图时换 `key`，缩放才会从头来。
- `ZoomPane` 默认要按住 Ctrl 才用滚轮缩放，免得页面滚不动。整块地方都用来看图时，设 `wheel="zoom"`。
- `Album` 不给 `height` 时随内容变高，全部画出。几百张以上请给 `height`，它会自己滚动，只画看得见的。
- 裁剪结果的坐标是转过九十度之后的图上的像素。`renderCrop` 从别的网站取图时，对方要允许跨域读取，否则会失败并提示。
- `Cropper` 默认留一圈边，框住大部分画面。编辑已有图片时加 `whole`，开始和重置都是整张；再给 `onKeep`，原样没动时就不重新生成。放在弹窗里、直接收文件内容的是 Forms 的 `ImageEditor`，它的文字也由 `MediaWordsProvider` 换。
- 手里是 `Blob` 不是地址时，用 `useObjectUrl` 换成能放进 `src` 的地址，换掉或离开时自己释放。
- `peaks="auto"` 会把整个文件读进内存解码，默认超过 60 MiB 时不画波形，不影响播放。通过 AudioPlayer 的 peakOptions.limit 配置字节数，或传入 Infinity 取消预算。长录音请提前算好峰值传进来。
- 用了内容安全策略时，本地文件和自动波形需要在 `img-src`、`media-src`、`connect-src` 里允许 `blob:`。
- 小窗播放只对有真实画面的视频出现；用 `paint` 画的画面没有小窗。系统不许全屏时，会改为铺满当前窗口。
- `describeFile` 得到的素材占着内存，用完调用 `releaseAsset`。
- SRT 没有说话人字段，导出时写成“姓名：内容”，再读回来会成为正文的一部分。需要保留说话人请用 VTT。

## 文案

默认中文。换英文或改个别句子：

```tsx
<Media.MediaWordsProvider words={Media.mediaEnglish}>…</Media.MediaWordsProvider>
<Media.MediaWordsProvider words={{ albumEmpty: "这趟还没拍照片" }}>…</Media.MediaWordsProvider>
```

## 样式

颜色、字号和圆角都取自共享变量。灯箱、视频和对比的舞台写了 `data-theme="dark"`，浅色主题下也是深色。类名以 `du-media-` 开头；对外稳定的是组件参数，不是类名和内部结构。
