import { useEffect, useState } from "react";
import { unbase64 } from "@daoris/documents";
import type { KeptFile } from "../gen/views.ts";
import type { Actions } from "./press.ts";
import type { Store } from "./store.ts";
import { turns } from "./turns.ts";

const shown = /^image\/(png|jpeg|gif|webp)$/, drawable = /^image\/(png|jpeg|gif|webp|bmp|avif|x-icon)$/;

/// Whether a file is a picture an agent can look at. A drawing kept as text, such as SVG, goes as its text.
export const isPicture = (file: Blob) => drawable.test(file.type);

/// The copy of a picture that is drawn, here and for a model, or nothing for a file that is not shown as one.
export const pictureOf = (file?: KeptFile) => file && (file.shown ?? (file.type && file.path));

// Every maker reads a picture this wide at full detail or makes it smaller itself, and each takes one of this size.
const widest = 2000, largest = 3_500_000;

/// The copy of a picture a model is shown, where the picture itself is too large for that or of a kind not every maker takes. Throws where the file is no
/// picture after all.
export async function smaller(file: Blob): Promise<Blob | undefined> {
  if (typeof createImageBitmap !== "function") return;
  const picture = await createImageBitmap(file);
  try {
    const scale = Math.min(1, widest / Math.max(picture.width, picture.height));
    if (scale === 1 && file.size <= largest && shown.test(file.type)) return;
    const canvas = new OffscreenCanvas(Math.max(1, Math.round(picture.width * scale)), Math.max(1, Math.round(picture.height * scale)));
    const pen = canvas.getContext("2d")!;
    pen.drawImage(picture, 0, 0, canvas.width, canvas.height);
    const drawn = await canvas.convertToBlob({ type: "image/png" });
    if (drawn.size <= largest) return drawn;
    // A photograph is far smaller as one. What was clear in it becomes white, as on a page.
    pen.globalCompositeOperation = "destination-over";
    pen.fillStyle = "white";
    pen.fillRect(0, 0, canvas.width, canvas.height);
    return await canvas.convertToBlob({ type: "image/jpeg", quality: 0.88 });
  } finally { picture.close(); }
}

/// A picture as one text, where it is kept among other words and not as a file.
export const asText = (picture: Blob) => new Promise<string>((done, fail) => {
  const reader = new FileReader();
  reader.onload = () => done(reader.result as string);
  reader.onerror = () => fail(reader.error);
  reader.readAsDataURL(picture);
});

// A card draws a picture no larger than this, on the finest screens too.
const side = 160;

/// The middle of a picture as a small square, which is all a card shows of it.
async function square(image: string) {
  if (typeof createImageBitmap !== "function") return image;
  const picture = await createImageBitmap(new Blob([unbase64(image.slice(image.indexOf(",") + 1))]));
  try {
    const { width, height } = picture, from = Math.min(width, height), to = Math.min(side, from), canvas = new OffscreenCanvas(to, to), pen = canvas.getContext("2d")!;
    pen.imageSmoothingQuality = "high";
    pen.drawImage(picture, (width - from) / 2, (height - from) / 2, from, from, 0, 0, to, to);
    return await asText(await canvas.convertToBlob({ type: "image/webp", quality: 0.8 }));
  } finally { picture.close(); }
}

/// Pictures read back from where Daoris keeps them. Each can take several megabytes, so only its small square is held, as long as the window is open: a
/// place is named by its content.
export function keptPictures(actions: Actions) {
  const small = new Map<string, () => Promise<string | undefined>>(), inTurn = turns(2);
  const whole = async (path: string) => (await actions.query("attachments", 0, "image", { path })).page?.image;
  return {
    whole,
    /// How the small square of a picture is read, the same function each time.
    small(path: string) {
      let load = small.get(path);
      if (!load) {
        let reading: Promise<string | undefined> | undefined;
        small.set(path, load = () => reading ??= inTurn([async () => { const image = await whole(path); return image && square(image); }]).then(([read]) => {
          // A failed read may succeed the next time the picture comes into view.
          if (read?.status !== "fulfilled" || !read.value) return reading = undefined;
          return read.value;
        }));
      }
      return load;
    },
  };
}
export type Pictures = ReturnType<typeof keptPictures>;

/// One picture as it is kept, for as long as it is looked at.
export function usePicture(store: Store, path?: string) {
  const [read, show] = useState<{ path: string; image?: string }>();
  useEffect(() => {
    let here = true;
    if (path) void store.pictures.whole(path).then(image => { if (here) show({ path, image }); });
    return () => { here = false; };
  }, [store, path]);
  return read?.path === path ? read?.image : undefined;
}
