/*
  别的目录已经做好的件都从这一处进来：按钮、图标、状态来自基础层，浮层来自导航，字段来自表单，
  缩略图与框选计算来自影音，逐词比较来自项目与记忆。对方改名或搬家时只改这个文件。
*/
export { useActing, type Acting } from "../foundation/act.ts";
export { announce } from "../foundation/announce.ts";
export { Button, buttonClass, ConfirmButton, CopyButton, IconButton } from "../foundation/Button.tsx";
export { Collapse } from "../foundation/Disclosure.tsx";
export { Empty, ErrorState } from "../foundation/Empty.tsx";
export { Callout, InlineMessage } from "../foundation/Feedback.tsx";
export { firstFocusable, isTyping } from "../foundation/focus.ts";
export { formatBytes, momentOf } from "../foundation/format.ts";
export { Hint } from "../foundation/Hint.tsx";
export { useControlled, useLatest, useNow, useRoving } from "../foundation/hooks.ts";
export { Icon, renderIcon, type IconName, type IconSource } from "../foundation/Icon.tsx";
export { ProgressBar, Skeleton } from "../foundation/Loading.tsx";
export { place, type Box } from "../foundation/place.ts";
export { Pressable } from "../foundation/Pressable.tsx";
export { fold, pinyinInitials } from "../foundation/search.ts";
export { Shortcut } from "../foundation/Shortcut.tsx";
export { Spinner } from "../foundation/Spinner.tsx";
export { Badge, Counter, StateMark, stateLook } from "../foundation/Status.tsx";
export { Clamp, Truncate } from "../foundation/Text.tsx";
export { Timestamp } from "../foundation/Time.tsx";
export { cx, hueOf, isComposing, mergeRefs, type Tone } from "../foundation/utils.ts";
export type { WorkState } from "../foundation/words.tsx";

export { Floating } from "../navigation/overlay/Floating";
export { ContextMenu, Menu, type MenuEntry } from "../navigation/overlay/Menu";
export type { DismissReason } from "../navigation/core/Layers";

export { Checkbox, Segmented, Switch } from "../forms/choice/Choice.tsx";
export { SearchField, TextArea } from "../forms/inputs/Text.tsx";

export { FileGlyph } from "../files/Glyph.tsx";
export { inferKind } from "../files/format.ts";
export { fileItems, isOutsideDrag, readOutsideFiles } from "../files/drag.ts";
export { useDropRegion } from "../files/drop.ts";

export { Picture } from "../media/Picture.tsx";
export { clamp, largestCrop, moveCrop, neighbour, resizeCrop, type CropHandle } from "../media/core/geometry.ts";
export { useDrag, useSize } from "../media/core/hooks.ts";

export { compareText } from "../documents/core/revise.ts";
