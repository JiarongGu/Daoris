import { fileWords } from "../words.ts";
import { RangeInput } from "../../foundation/input.tsx";
import { useRef, useState } from "react";
import { AssetBoard, DropZone, FileGlyph, FileName, kindLabel } from "../index.ts";
import type { FileEntry, FileKind } from "../index.ts";
import { Segments } from "../../foundation/segments.tsx";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { scene } from "./sample.ts";

const names = ["入口灯串", "热红酒摊", "合唱排练", "孩子们的雪灯", "手工蜡烛", "旧书摊", "收摊之后"];
const first: readonly FileEntry[] = names.map((name, index) => ({ id: `asset-${index}`, name: index === 2 ? `${name}.mp4` : `${name}.jpg`, size: (2 + index * 0.7) * 1024 * 1024, duration: index === 2 ? 32 : undefined, thumbnail: scene(index + 11, index % 2 === 1) }));
const spare = ["木偶戏台", "暖炉旁", "第一场雪", "街角的树", "烤栗子"];

export function AssetDemo() {
  const [entries, setEntries] = useState(first);
  const [captions, setCaptions] = useState<Readonly<Record<string, string>>>({ "asset-0": "从街口看过来" });
  const [captioned, setCaptioned] = useState(false);
  const [locked, setLocked] = useState(false);
  const [said, setSaid] = useState("拖一张试试，或者用键盘：空格拿起，方向键挪，再按空格放下。");
  const count = useRef(0);

  const insert = (added: readonly FileEntry[], beforeId: string | null) =>
    setEntries((before) => {
      const at = beforeId === null ? before.length : before.findIndex((entry) => entry.id === beforeId);
      return [...before.slice(0, at), ...added, ...before.slice(at)].slice(0, 12);
    });

  return (
    <>
      <div className="du-files-demo-bar">
        <Checkbox checked={captioned} onChange={setCaptioned} label="写说明" />
        <Checkbox checked={locked} onChange={setLocked} label="只能看" />
        <span role="status">{said}</span>
      </div>
      <div className="du-files-demo-panel">
        <AssetBoard
          label="市集相册"
          entries={entries}
          leadLabel="封面"
          max={12}
          disabled={locked}
          onReorder={({ ids, order }) => {
            const byId = new Map(entries.map((entry) => [entry.id, entry]));
            setEntries(order.flatMap((id) => byId.get(id) ?? []));
            setSaid(`挪了 ${ids.length} 项，现在封面是“${byId.get(order[0] ?? "")?.name}”`);
          }}
          onRemove={(gone) => {
            setEntries((before) => before.filter((entry) => !gone.includes(entry)));
            setSaid(`移除了 ${gone.length} 项`);
          }}
          onAdd={() => {
            const serial = (count.current += 1);
            insert([{ id: `added-${serial}`, name: `${spare[serial % spare.length]}.jpg`, size: 2_400_000, thumbnail: scene(serial + 30, serial % 2 === 0) }], null);
          }}
          onReceive={({ files }, beforeId) => {
            insert(
              files.map((file) => ({ id: `outside-${(count.current += 1)}`, name: file.name, size: file.size })),
              beforeId,
            );
            setSaid(`收到 ${files.length} 个文件，只读了名字和大小`);
          }}
          captions={captioned ? captions : undefined}
          onCaptionChange={captioned ? (entry, caption) => setCaptions((before) => ({ ...before, [entry.id]: caption })) : undefined}
        />
      </div>
    </>
  );
}

export function DropDemo() {
  const [state, setState] = useState<"ready" | "busy" | "full" | "off">("ready");
  const [got, setGot] = useState<readonly string[]>([]);
  const rules = { accept: "image/*,.pdf", maxSize: 5 * 1024 * 1024, maxFiles: 6, already: state === "full" ? 6 : got.length, taken: got };
  return (
    <>
      <div className="du-files-demo-bar">
        <Segments size="sm"
          label="拖放区的情形"
          value={state}
          onChange={setState}
          options={[
            { value: "ready", label: "能收" },
            { value: "busy", label: "正在处理" },
            { value: "full", label: "满了" },
            { value: "off", label: "不能用" },
          ]}
        />
        <span>{got.length === 0 ? "只收图片和 PDF，单个不超过 5 MB。故意放一个别的看看。" : `收到：${got.join("、")}`}</span>
      </div>
      <div className="du-files-demo-two">
        <DropZone {...rules} busy={state === "busy"} disabled={state === "off"} disabledReason="你没有在这里添加的权限" onFiles={({ accepted }) => setGot((before) => [...before, ...accepted.map((file) => file.name)])} />
        <div className="du-files-demo-stack">
          <DropZone {...rules} variant="strip" busy={state === "busy"} disabled={state === "off"} title="换一张封面" multiple={false} onFiles={({ accepted }) => setGot((before) => [...before, ...accepted.map((file) => file.name)])} />
          <DropZone {...rules} variant="cover" disabled={state === "off"} onFiles={({ accepted }) => setGot((before) => [...before, ...accepted.map((file) => file.name)])}>
            <div className="du-files-demo-note">
              <strong>包住任何内容</strong>
              <p>平时看不见，拖着文件经过才盖上来。适合聊天记录、文档和整个窗口。</p>
            </div>
          </DropZone>
        </div>
      </div>
    </>
  );
}

const kinds: readonly [FileKind, string][] = [
  ["folder", ""], ["image", "png"], ["video", "mp4"], ["audio", "mp3"], ["document", "docx"], ["pdf", "pdf"], ["sheet", "xlsx"], ["slides", "pptx"],
  ["text", "txt"], ["code", "ts"], ["design", "psd"], ["model", "glb"], ["font", "otf"], ["archive", "zip"], ["other", "dat"],
];

export function GlyphDemo() {
  const [width, setWidth] = useState(210);
  return (
    <div className="du-files-demo-panel">
      <ul className="du-files-demo-glyphs">
        {kinds.map(([kind, extension]) => (
          <li key={kind}>
            <FileGlyph kind={kind} size={52} extension={extension} />
            <span>
              <FileGlyph kind={kind} size={18} />
              {kindLabel(fileWords.zh, kind)}
            </span>
          </li>
        ))}
      </ul>
      <label className="du-files-demo-width">
        <span>名字从中间省略，拖动看看</span>
        <RangeInput min={90} max={420} value={width} onChange={setWidth} />
      </label>
      <div className="du-files-demo-names" style={{ width }}>
        <FileName name="冬日市集_场地布置与动线说明_第3版.docx" />
        <FileName name="冬日市集_场地布置与动线说明_第4版.docx" />
        <FileName name="冬日市集_场地布置与动线说明_第4版.docx" query="动线 第4" />
        <FileName name="winter-market-layout-final-final-2.tar.gz" />
      </div>
    </div>
  );
}
