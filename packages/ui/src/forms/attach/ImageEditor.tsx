import { Cropper } from "../../media/Cropper.tsx";
import type { CropRatio } from "../../media/Cropper.tsx";
import type { CropOutput } from "../../media/core/crop.ts";
import { useObjectUrl } from "../../media/core/source.ts";
import { useMediaWords } from "../../media/core/words.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { useWords } from "../core/words.tsx";

export interface ImageEditorProps {
  open: boolean;
  /** 图片地址或内容 */
  source: Blob | string;
  name: string;
  onClose: () => void;
  onApply: (file: Blob) => void;
}

/** 在弹窗里旋转、翻转、校正、裁切一张图。原图不动，点应用才生成新的一份，分辨率与原图一致；什么都没改就只是关上。 */
export function ImageEditor({ open, name, onClose, ...rest }: ImageEditorProps) {
  const words = useWords();
  return (
    <Dialog open={open} onOpenChange={onClose} title={`${words.editPicture} · ${name}`} width="lg">
      <Work name={name} onClose={onClose} {...rest} />
    </Dialog>
  );
}

function Work({ source, name, onClose, onApply }: Omit<ImageEditorProps, "open">) {
  const words = useMediaWords();
  const src = useObjectUrl(source);
  const ratios: readonly CropRatio[] = [
    { id: "free", label: words.ratioFree }, { id: "original", label: words.ratioOriginal, value: "original" },
    { id: "1:1", label: "1:1", value: 1 }, { id: "4:3", label: "4:3", value: 4 / 3 }, { id: "3:4", label: "3:4", value: 3 / 4 },
    { id: "16:9", label: "16:9", value: 16 / 9 },
  ];
  // jpeg 和 webp 存回原来的格式，其余存成 png，透明的地方不会变黑
  const type: CropOutput["type"] = source instanceof Blob && (source.type === "image/jpeg" || source.type === "image/webp") ? source.type : "image/png";
  if (!src) return null;
  return <Cropper whole src={src} alt={name} ratios={ratios} output={{ type }} onCancel={onClose} onKeep={onClose} onApply={onApply} />;
}
