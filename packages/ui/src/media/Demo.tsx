import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { Button, IconButton } from "../foundation/button.tsx";
import { Segments } from "./controls.tsx";
import { brokenPicture, manyPictures, pictures, uncoloured } from "./demo/pictures.ts";
import { brokenSound, chapters, cues as firstCues, englishTrack, length, notes, sample, seaDay, type Sample } from "./demo/sound.ts";
import {
  Album, AssetCard, AssetPreview, AudioPlayer, Compare, Cropper, describeFile, formatBytes, formatCaptions, formatTime, Lightbox, MarkerList,
  mediaEnglish, MediaWordsProvider, parseCaptions, Picture, releaseAsset, Transcript, useMediaDeck, useMediaWords, VideoPlayer, ZoomPane,
  type AlbumLayout, type CropValue, type Cue, type Marker, type MediaAsset, type Span,
} from "./index.ts";
import "./demo/demo.css";

const pages = [
  { id: "album", label: "图片与相册", Page: Pictures },
  { id: "detail", label: "细看与裁剪", Page: Details },
  { id: "compare", label: "对比", Page: Comparing },
  { id: "audio", label: "音频", Page: Audio },
  { id: "video", label: "视频与字幕", Page: Video },
  { id: "asset", label: "素材", Page: Assets },
] as const;

export default function Demo() {
  const [at, setAt] = useState(0);
  const [english, setEnglish] = useState(false);
  const tabs = useRef<HTMLElement>(null);
  const { Page, label, id } = pages[at];
  const walk = (event: KeyboardEvent) => {
    const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
    if (!step) return;
    event.preventDefault();
    const next = (at + step + pages.length) % pages.length;
    setAt(next);
    tabs.current?.querySelectorAll<HTMLElement>("[role=tab]")[next]?.focus();
  };
  return (
    <MediaWordsProvider words={english ? mediaEnglish : {}}>
      <div className="du-media-demo">
        <nav ref={tabs} role="tablist" aria-label="媒体组件" onKeyDown={walk}>
          {pages.map((page, index) => (
            <button key={page.id} type="button" role="tab" id={`du-media-tab-${page.id}`} aria-selected={index === at} aria-controls="du-media-page"
              tabIndex={index === at ? 0 : -1} onClick={() => setAt(index)}>{page.label}</button>
          ))}
        </nav>
        <div className="du-media-demo-page" role="tabpanel" id="du-media-page" aria-labelledby={`du-media-tab-${id}`} aria-label={label}>
          <Page />
          <div className="du-media-demo-row">
            <Button size="sm" aria-pressed={english} tone={english ? "accent" : undefined} onClick={() => setEnglish(!english)}>组件自带文案换成英文</Button>
          </div>
        </div>
      </div>
    </MediaWordsProvider>
  );
}

function Part({ title, note, tools, children }: { title: string; note?: string; tools?: ReactNode; children: ReactNode }) {
  return (
    <section className="du-media-demo-part">
      <header><div><h2>{title}</h2>{note && <p>{note}</p>}</div>{tools && <div className="du-media-demo-row">{tools}</div>}</header>
      {children}
    </section>
  );
}

const Said = ({ children }: { children: ReactNode }) => <p className="du-media-demo-said" role="status">{children}</p>;

/** 声音第一次用到时才合成，先让页面画出来。 */
function useSample(): Sample | undefined {
  const [ready, setReady] = useState<Sample>();
  useEffect(() => {
    const timer = window.setTimeout(() => setReady(sample()), 30);
    return () => window.clearTimeout(timer);
  }, []);
  return ready;
}

function save(blob: Blob, name: string) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = name;
  link.click();
  // 下载开始之后再放掉
  window.setTimeout(() => URL.revokeObjectURL(url), 10_000);
}

/* ---------- 图片与相册 ---------- */

function Pictures() {
  const [layout, setLayout] = useState<AlbumLayout>("justified");
  const [state, setState] = useState<"ready" | "coming" | "empty" | "many">("ready");
  const [chosen, setChosen] = useState<string[]>([]);
  const [open, setOpen] = useState(false);
  const [index, setIndex] = useState(0);
  const [progress, setProgress] = useState(0.18);
  const [arrived, setArrived] = useState(false);
  const [many] = useState(() => manyPictures(400));
  const words = useMediaWords();

  useEffect(() => {
    if (arrived) return;
    const timer = window.setInterval(() => setProgress((old) => Math.min(1, old + 0.04)), 400);
    return () => window.clearInterval(timer);
  }, [arrived]);
  useEffect(() => {
    if (progress >= 1) setArrived(true);
  }, [progress]);

  const items = state === "empty" ? [] : state === "coming" ? pictures.slice(0, 3) : state === "many" ? many : pictures;
  const show = (at: number) => {
    setIndex(at);
    setOpen(true);
  };

  return (
    <>
      <Part title="单张图片" note="先占位再显示，坏了能重试，还在生成时有进度。">
        <div className="du-media-demo-grid">
          <Picture src={pictures[0].src} alt={pictures[0].alt} width={1600} height={1067} caption="点开看大图" badge="4K" onOpen={() => show(0)} />
          <Picture src={arrived ? pictures[4].src : undefined} alt={pictures[4].alt} ratio={1.5} progress={progress} pendingText="正在生成“沙丘”" tint="#ecd2b0"
            caption={arrived ? "生成好了" : "生成中，大约十秒"} />
          <Picture src={brokenPicture} alt="一张损坏的图" ratio={1.5} caption="文件损坏" />
          <Picture src={pictures[1].src} alt={pictures[1].alt} ratio={1.5} focus="50% 20%" caption="竖图裁成横图，保住山顶" />
        </div>
      </Part>
      <Part title="相册" note="勾选一张后，单击就是继续勾选；Shift 连选，Ctrl A 全选，方向键走动，空格勾选，回车打开。"
        tools={<>
          <Segments label="排法" value={layout} onChange={setLayout}
            options={[{ value: "justified", label: "等高" }, { value: "masonry", label: "等宽" }, { value: "grid", label: "方格" }]} />
          <Segments label="状态" value={state} onChange={setState}
            options={[{ value: "ready", label: "九张" }, { value: "coming", label: "还在来" }, { value: "many", label: "四百张" }, { value: "empty", label: "空" }]} />
        </>}>
        <Album key={state} label="沿海采风" items={items} layout={layout} size={layout === "justified" ? 176 : 190} pending={state === "coming" ? 5 : 0}
          height={state === "many" ? 460 : undefined} selectable selected={chosen} onSelectedChange={setChosen} onOpen={(_, at) => show(at)} />
        <div className="du-media-demo-row">
          <Said>{chosen.length ? words.selectedCount(chosen.length) : "还没有选中"}</Said>
          {chosen.length > 0 && <Button size="sm" onClick={() => setChosen([])}>取消选择</Button>}
        </div>
      </Part>
      <Lightbox items={items.length ? items : pictures} open={open} index={index} onIndexChange={setIndex} onClose={() => setOpen(false)} loop
        actions={(item) => (
          <IconButton icon={chosen.includes(item.id) ? "check" : "plus"} label={chosen.includes(item.id) ? "取消选中" : "选中这张"} pressed={chosen.includes(item.id)} tone={chosen.includes(item.id) ? "accent" : undefined} onClick={() => setChosen((old) => (old.includes(item.id) ? old.filter((id) => id !== item.id) : [...old, item.id]))} />
        )}
        details={(item) => (
          <dl className="du-media-demo-facts">
            <div><dt>名称</dt><dd>{item.title}</dd></div>
            <div><dt>尺寸</dt><dd>{item.width} × {item.height}</dd></div>
            <div><dt>画面</dt><dd>{item.alt}</dd></div>
          </dl>
        )} />
    </>
  );
}

/* ---------- 细看与裁剪 ---------- */

const boxes = [
  { x: 990, y: 640, width: 200, height: 210, label: "帆船" },
  { x: 640, y: 372, width: 128, height: 128, label: "太阳" },
];

function Details() {
  const [boxed, setBoxed] = useState(true);
  const [zoom, setZoom] = useState("适合窗口");
  const [avatar, setAvatar] = useState(false);
  const [which, setWhich] = useState("bay");
  const [crop, setCrop] = useState<CropValue>();
  const [result, setResult] = useState<{ url: string; bytes: number; width: number; height: number }>();
  const [refuse, setRefuse] = useState(false);
  const picture = pictures.find((item) => item.id === which) ?? pictures[0];

  // 换掉或离开时放掉旧结果
  useEffect(() => () => {
    if (result) URL.revokeObjectURL(result.url);
  }, [result]);

  return (
    <>
      <Part title="缩放与平移" note="按住 Ctrl 滚动或双指捏合来缩放，双击放大，拖动移动，R 旋转。图上的框跟着一起动，线宽不变。"
        tools={<Button size="sm" aria-pressed={boxed} tone={boxed ? "accent" : undefined} onClick={() => setBoxed(!boxed)}>显示识别框</Button>}>
        <ZoomPane src={pictures[0].src} alt={pictures[0].alt} width={1600} height={1067} style={{ height: 420 }}
          onZoomChange={(value, fitted) => setZoom(fitted ? "适合窗口" : `${Math.round(value * 100)}%`)}
          overlay={boxed ? ({ zoom: scale }) => boxes.map((box) => (
            <div key={box.label} className="du-media-demo-box" style={{ left: box.x, top: box.y, width: box.width, height: box.height, borderWidth: 2 / scale }}>
              <span style={{ fontSize: 12 / scale }}>{box.label}</span>
            </div>
          )) : undefined} />
        <Said>当前：{zoom}</Said>
      </Part>
      <Part title="裁剪" note="拖框或拖把手，也可以直接写宽高。选中把手后方向键一次一个像素，Shift 一次十个。"
        tools={<>
          <Segments label="用途" value={avatar ? "avatar" : "photo"} onChange={(value) => { setAvatar(value === "avatar"); setCrop(undefined); }}
            options={[{ value: "photo", label: "照片" }, { value: "avatar", label: "头像" }]} />
          <Segments label="图片" value={which} onChange={(id) => { setWhich(id); setCrop(undefined); }}
            options={[{ value: "bay", label: "横图" }, { value: "peak", label: "竖图" }, { value: "town", label: "方图" }]} />
          <Button size="sm" aria-pressed={refuse} tone={refuse ? "accent" : undefined} onClick={() => setRefuse(!refuse)}>让保存失败</Button>
        </>}>
        <Cropper key={`${which}-${avatar}`} src={picture.src} alt={picture.alt} round={avatar} ratios={avatar ? [{ id: "square", label: "1:1", value: 1 }] : undefined}
          output={{ longest: avatar ? 512 : 2048 }} value={crop} onChange={setCrop} style={{ minHeight: 560 }}
          onApply={async (image, value) => {
            await new Promise((done) => setTimeout(done, 500));
            if (refuse) throw new Error("示例里故意失败");
            setResult({ url: URL.createObjectURL(image), bytes: image.size, width: Math.round(value.width), height: Math.round(value.height) });
          }} />
        {result && (
          <div className="du-media-demo-row">
            <img className="du-media-demo-result" src={result.url} alt="裁剪结果" />
            <Said>框选 {result.width} × {result.height}，导出 {formatBytes(result.bytes)}</Said>
          </div>
        )}
      </Part>
    </>
  );
}

/* ---------- 对比 ---------- */

function Comparing() {
  const [broken, setBroken] = useState(false);
  const [position, setPosition] = useState(50);
  return (
    <Part title="前后对比" note="拖动分界线或用方向键，双击分界线回到正中。放大后两边一起动。"
      tools={<Button size="sm" aria-pressed={broken} tone={broken ? "accent" : undefined} onClick={() => setBroken(!broken)}>让一张图损坏</Button>}>
      <Compare before={{ src: uncoloured, alt: "调色前的海湾", label: "原片" }} after={{ src: broken ? brokenPicture : pictures[0].src, alt: "调色后的海湾", label: "调色后" }}
        position={position} onPositionChange={setPosition} />
      <Said>位置 {Math.round(position)}%</Said>
    </Part>
  );
}

/* ---------- 音频 ---------- */

const nextMarker = (list: readonly Marker[], time: number): Marker => {
  let serial = list.length + 1;
  while (list.some((marker) => marker.id === `new-${serial}`)) serial += 1;
  return { id: `new-${serial}`, time, label: `标记 ${serial}`, author: "我" };
};

function Audio() {
  const sound = useSample();
  const deck = useMediaDeck({ volume: 0.7 });
  const [markers, setMarkers] = useState<Marker[]>(notes);
  const [section, setSection] = useState<Span | null>(null);
  const [state, setState] = useState<"ready" | "pending" | "broken">("ready");
  const src = state === "pending" ? undefined : state === "broken" ? brokenSound : sound?.url;
  return (
    <>
      <Part title="完整播放器" note="在波形上点一下跳转，拖一段来循环；Ctrl 滚动放大波形；标记可以直接拖。空格播放，J、L 跳十秒，N 加标记。"
        tools={<Segments label="状态" value={state} onChange={setState}
          options={[{ value: "ready", label: "正常" }, { value: "pending", label: "没准备好" }, { value: "broken", label: "打不开" }]} />}>
        <div className="du-media-demo-pair">
          <div className="du-media-demo-stack">
            <AudioPlayer src={src} deck={deck} title="海的一天 · 配乐小样" subtitle="五声音阶，四段，共四十八秒" artwork={pictures[0].src} peaks={sound?.peaks} duration={length}
              markers={markers} sectionable onSectionChange={setSection}
              onMarkerMove={(marker, time) => setMarkers((old) => old.map((item) => (item.id === marker.id
                ? { ...item, time, ...(item.end === undefined ? {} : { end: Math.min(length, time + item.end - item.time) }) } : item)))}
              onMarkerAdd={(time) => setMarkers((old) => [...old, nextMarker(old, time)])}
              actions={<IconButton icon="file" label="保存为 WAV" disabled={!sound} onClick={async () => sound && save(await (await fetch(sound.url)).blob(), "海的一天.wav")} />} />
            <Said>{section ? `选段 ${formatTime(section.start, { digits: 1 })} – ${formatTime(section.end, { digits: 1 })}` : "还没有选段"}</Said>
          </div>
          <MarkerList markers={markers} deck={deck} author="我" onChange={setMarkers} />
        </div>
      </Part>
      <Part title="一行播放器" note="放在会话里的语音。开始放一条，别的会自己停下。">
        <div className="du-media-demo-grid" style={{ gridTemplateColumns: "repeat(auto-fill, minmax(min(100%, 320px), 1fr))" }}>
          <AudioPlayer layout="compact" src={sound?.url} title="语音，老周" peaks={sound?.peaks} duration={length} />
          <AudioPlayer layout="compact" src={sound?.url} title="语音，波形自动计算" peaks="auto" duration={length} />
          <AudioPlayer layout="compact" src={sound?.url} title="语音，没有波形" duration={length} />
          <AudioPlayer layout="compact" src={brokenSound} title="语音，损坏" />
        </div>
      </Part>
    </>
  );
}

/* ---------- 视频与字幕 ---------- */

function Video() {
  const sound = useSample();
  const deck = useMediaDeck({ volume: 0.7 });
  const [cues, setCues] = useState<Cue[]>(firstCues);
  const [markers, setMarkers] = useState<Marker[]>(notes);
  const [said, setSaid] = useState("字幕稿里悬停一句可以修改，改动立刻显示在画面上。");
  const [state, setState] = useState<"ready" | "pending" | "broken">("ready");
  const file = useRef<HTMLInputElement>(null);
  const words = useMediaWords();

  const load = async (picked: File | undefined) => {
    if (!picked) return;
    try {
      const read = parseCaptions(await picked.text());
      if (read.cues.length) setCues(read.cues);
      setSaid(read.cues.length
        ? [`读入 ${read.cues.length} 句`, ...read.problems.slice(0, 3).map(words.captionProblem)].join("；")
        : "这个文件里没有读到字幕，原来的字幕没有变动。");
    } catch {
      setSaid("没能读取这个文件，原来的字幕没有变动。");
    }
  };

  return (
    <Part title="视频、章节与字幕稿" note="画面由代码按时间画出，声音在本机合成，两者同步。空格播放，F 全屏，C 字幕，N 加标记，逗号句号调速。"
      tools={<Segments label="状态" value={state} onChange={setState}
        options={[{ value: "ready", label: "正常" }, { value: "pending", label: "没准备好" }, { value: "broken", label: "打不开" }]} />}>
      <div className="du-media-demo-pair">
        <VideoPlayer deck={deck} title="海的一天" src={state === "pending" ? undefined : state === "broken" ? brokenSound : sound?.url} paint={state === "broken" ? undefined : seaDay}
          chapters={chapters} markers={markers} tracks={[{ id: "zh", label: "中文", language: "zh-Hans", cues }, englishTrack]} defaultTrack="zh"
          onMarkerAdd={(time) => setMarkers((old) => [...old, nextMarker(old, time)])} />
        <Transcript cues={cues} deck={deck}
          onCueChange={(cue) => setCues((old) => old.map((item) => (item.id === cue.id ? cue : item)).sort((a, b) => a.start - b.start))}
          onCueRemove={(cue) => setCues((old) => old.filter((item) => item.id !== cue.id))} />
      </div>
      <div className="du-media-demo-row">
        <Button size="sm" onClick={() => file.current?.click()}>导入字幕</Button>
        <Button size="sm" onClick={() => save(new Blob([formatCaptions(cues, "vtt")], { type: "text/vtt" }), "海的一天.vtt")}>导出 VTT</Button>
        <Button size="sm" onClick={() => save(new Blob([formatCaptions(cues, "srt")], { type: "text/plain" }), "海的一天.srt")}>导出 SRT</Button>
        <Button size="sm" onClick={() => setCues([])}>清空字幕</Button>
        <Button size="sm" onClick={() => setCues(firstCues)}>恢复字幕</Button>
        <input ref={file} type="file" accept=".srt,.vtt" hidden onChange={(event) => {
          void load(event.currentTarget.files?.[0]);
          // 清掉，才能再选同一个文件
          event.currentTarget.value = "";
        }} />
      </div>
      <Said>{said}</Said>
      <MarkerList markers={markers} deck={deck} author="我" onChange={setMarkers} />
    </Part>
  );
}

/* ---------- 素材 ---------- */

function Assets() {
  const sound = useSample();
  const [own, setOwn] = useState<MediaAsset[]>([]);
  const [gone, setGone] = useState<string[]>([]);
  const [fixed, setFixed] = useState(false);
  const [progress, setProgress] = useState(0.1);
  const [current, setCurrent] = useState("photo");
  const [layout, setLayout] = useState<"tile" | "row">("tile");
  const file = useRef<HTMLInputElement>(null);
  const latest = useRef(own);
  useEffect(() => {
    latest.current = own;
  }, [own]);
  useEffect(() => () => latest.current.forEach(releaseAsset), []);
  useEffect(() => {
    const timer = window.setInterval(() => setProgress((old) => (old >= 1 ? 1 : Math.min(1, old + 0.03))), 350);
    return () => window.clearInterval(timer);
  }, []);

  const samples: MediaAsset[] = [
    { id: "photo", name: "海湾的傍晚-最终版.svg", kind: "image", type: "image/svg+xml", src: pictures[0].src, width: 1600, height: 1067, bytes: pictures[0].src.length, added: "今天 17:42" },
    { id: "music", name: "海的一天-配乐小样.wav", kind: "audio", type: "audio/wav", src: sound?.url, bytes: sound?.bytes, duration: length, peaks: sound?.peaks, status: sound ? "ready" : "loading", added: "今天 16:08" },
    { id: "film", name: "海的一天.mp4", kind: "video", src: sound?.url, thumb: pictures[0].src, duration: length, width: 1600, height: 900, status: sound ? "ready" : "loading", tracks: [{ id: "zh", label: "中文", language: "zh-Hans", cues: firstCues }], added: "昨天" },
    { id: "sending", name: "沙丘全景-未压缩.tif", kind: "image", thumb: pictures[4].src, src: pictures[4].src, width: 1800, height: 1000, bytes: 48_300_000, status: progress < 1 ? "uploading" : "ready", progress },
    { id: "failed", name: "采访录音-第二段.m4a", kind: "audio", src: sound?.url, peaks: sound?.peaks, duration: length, status: fixed ? "ready" : "failed", problem: "转码中断，原文件还在" },
    { id: "missing", name: "旧港口航拍.mov", kind: "video", status: "missing" },
    { id: "project", name: "海的一天-剪辑工程.prproj", kind: "other", bytes: 3_420_000 },
  ];
  const list = [...own, ...samples].filter((asset) => !gone.includes(asset.id));
  const shown = list.find((asset) => asset.id === current);

  const add = async (files: FileList | null) => {
    const added = await Promise.all([...files ?? []].map(describeFile));
    if (!added.length) return;
    setOwn((old) => [...added, ...old]);
    setCurrent(added[0].id);
  };
  const remove = (asset: MediaAsset) => {
    setGone((old) => [...old, asset.id]);
    if (own.includes(asset)) {
      releaseAsset(asset);
      setOwn((old) => old.filter((item) => item !== asset));
    }
  };

  return (
    <Part title="素材与预览" note="可以打开自己的图片、音频和视频，文件只在本机读取。"
      tools={<>
        <Segments label="样式" value={layout} onChange={setLayout} options={[{ value: "tile", label: "卡片" }, { value: "row", label: "列表" }]} />
        <Button size="sm" variant="solid" onClick={() => file.current?.click()}>打开文件</Button>
        {gone.length > 0 && <Button size="sm" onClick={() => setGone([])}>恢复示例</Button>}
        <input ref={file} type="file" multiple hidden accept="image/*,audio/*,video/*" onChange={(event) => {
          // 先把选中的文件取出来，清空输入框会让列表跟着变空
          const picked = event.currentTarget;
          void add(picked.files).finally(() => { picked.value = ""; });
        }} />
      </>}>
      <div className="du-media-demo-grid" style={layout === "tile" ? { gridTemplateColumns: "repeat(auto-fill, minmax(min(100%, 168px), 1fr))" } : { gap: 8, gridTemplateColumns: "repeat(auto-fill, minmax(min(100%, 300px), 1fr))" }}>
        {list.map((asset) => (
          <AssetCard key={asset.id} asset={asset} layout={layout} selected={asset.id === current} onOpen={({ id }) => setCurrent(id)}
            onRetry={({ id }) => (id === "failed" ? setFixed(true) : setCurrent(id))} onRemove={remove} />
        ))}
      </div>
      <AssetPreview asset={shown} paint={shown?.id === "film" ? seaDay : undefined} style={{ minHeight: 480 }} onRetry={({ id }) => id === "failed" && setFixed(true)} />
    </Part>
  );
}
