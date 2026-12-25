import { useCallback, useRef } from "react";

export interface PickOptions {
  /** 与 input 的 accept 同一写法。 */
  accept?: string | undefined;
  /** 默认可以选几个。 */
  multiple?: boolean;
  /** 选一个文件夹，得到里面的全部文件。 */
  folder?: boolean;
  /** 在手机和平板上直接打开相机。 */
  camera?: boolean;
}

/** 系统的选择文件框。把 input 放进页面，按下按钮时调用 open。连着两次选同一个文件也会收到。 */
export function useFilePick(onFiles: (files: File[]) => void) {
  const box = useRef<HTMLInputElement>(null);
  const open = useCallback(({ accept = "", multiple = true, folder = false, camera = false }: PickOptions = {}) => {
    const input = box.current;
    if (!input) return;
    input.accept = accept;
    input.multiple = multiple;
    input.toggleAttribute("webkitdirectory", folder);
    if (camera) input.setAttribute("capture", "environment");
    else input.removeAttribute("capture");
    // 清空后，再选同一个文件也会有变化
    input.value = "";
    input.click();
  }, []);
  const input = (
    <input ref={box} type="file" hidden multiple tabIndex={-1} onChange={(event) => {
      const files = [...(event.target.files ?? [])];
      if (files.length) onFiles(files);
    }} />
  );
  return { open, input };
}
