/// Text a line can break wherever it likes (a space, or a script written without them: Han, kana, Hangul) wraps as text does.
const wraps = /[\s\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}]/u;

/// Whether a text is one unbroken run (a folder) that the `Cut` atom cuts in its middle when it does not fit its width; anything else wraps.
export const cuttable = (text: string): boolean => !wraps.test(text);
