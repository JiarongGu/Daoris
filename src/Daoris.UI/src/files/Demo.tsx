import type { ReactNode } from "react";
import "./base.css";
import "./demo/demo.css";
import { AssetDemo, DropDemo, GlyphDemo } from "./demo/AssetDemo.tsx";
import { BrowserDemo } from "./demo/BrowserDemo.tsx";
import { HistoryDemo } from "./demo/HistoryDemo.tsx";
import { PickerDemo } from "./demo/PickerDemo.tsx";
import { useShelf } from "./demo/store.ts";
import { ConflictDemo, TransferDemo } from "./demo/TransferDemo.tsx";

const chapters = [
  ["browse", "文件管理"],
  ["assets", "素材排序"],
  ["drop", "收文件"],
  ["picker", "选择器"],
  ["transfer", "传输"],
  ["conflict", "同名冲突"],
  ["history", "版本与历史"],
  ["glyph", "图形与名字"],
] as const;

function Chapter({ id, title, text, children }: { id: (typeof chapters)[number][0]; title: string; text: string; children: ReactNode }) {
  return (
    <section id={`files-${id}`} aria-labelledby={`files-${id}-title`} className="du-files-demo-chapter">
      <h2 id={`files-${id}-title`}>{title}</h2>
      <p>{text}</p>
      {children}
    </section>
  );
}

/** 文件与传输的示例。文件都在内存里，刷新就复原；拖进来的文件只读名字、类型和大小。 */
export default function Demo() {
  const shelf = useShelf();
  return (
    <div className="du-files-root du-files-demo">
      <nav aria-label="本页内容" className="du-files-demo-nav">
        {chapters.map(([id, name]) => (
          <button key={id} type="button" onClick={() => document.getElementById(`files-${id}`)?.scrollIntoView({ block: "start" })}>
            {name}
          </button>
        ))}
      </nav>
      <Chapter id="browse" title="文件管理" text="目录、路径、文件格、明细和历史接在一起。这里的改名、移动、删除都真的生效，也都能撤销。">
        <BrowserDemo shelf={shelf} />
      </Chapter>
      <Chapter id="assets" title="素材排序" text="先后有意义的一组素材。按住 Ctrl 点几张，可以一起拖。">
        <AssetDemo />
      </Chapter>
      <Chapter id="drop" title="收文件" text="拖、粘贴、点开选都行。不收的逐个说明原因，收下的不受影响。">
        <DropDemo />
      </Chapter>
      <Chapter id="picker" title="选择器" text="打开、多选、选文件夹、另存。用的是上面那份文件，在那边改了名，这里也会变。">
        <PickerDemo shelf={shelf} />
      </Chapter>
      <Chapter id="transfer" title="传输" text="进度、停、续、重试和插队。完成或出问题时，读屏会听到一声。">
        <TransferDemo />
      </Chapter>
      <Chapter id="conflict" title="同名冲突" text="把两份摆在一起比，再决定留哪份。能一起处理，也能逐个来。">
        <ConflictDemo />
      </Chapter>
      <Chapter id="history" title="版本与历史" text="版本管一个文件的内容，历史管文件夹里发生过的事。恢复和撤销都不会丢东西。">
        <HistoryDemo />
      </Chapter>
      <Chapter id="glyph" title="图形与名字" text="同一类型在各种尺寸里颜色一致。长名字省略中间，留住开头和扩展名。">
        <GlyphDemo />
      </Chapter>
    </div>
  );
}
