import { useLayoutEffect, useState } from "react";

/** 能放进 src 的地址。给的是文件内容就现做一个，换掉或离开时自己释放；给的是地址就原样返回。 */
export function useObjectUrl(source: Blob | string | null | undefined): string | undefined {
  const [made, setMade] = useState<{ of: Blob; url: string }>();
  const blob = source instanceof Blob ? source : undefined;
  // 画出来之前就换好，打开时不会先闪一下空的
  useLayoutEffect(() => {
    if (!blob) return;
    const url = URL.createObjectURL(blob);
    setMade({ of: blob, url });
    return () => URL.revokeObjectURL(url);
  }, [blob]);
  return typeof source === "string" ? source || undefined : made && made.of === blob ? made.url : undefined;
}
