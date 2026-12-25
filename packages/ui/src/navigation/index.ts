/** Navigation: the window and its parts, what leads through them, what opens over them, and what can be done. */

export { NavigationProvider, zhLabels, enLabels, type NavigationLabels, type NavigationProviderProps } from "./core/labels";
export { floating, type DismissReason } from "./core/layers";
export type { Align, Side } from "./core/position";
export type { IconLike } from "./core/icon";
export { composing, isMac } from "./core/keys";
export { find as findText, initials as pinyinInitials, type Found } from "./core/search";

export { Workspace, useWorkspace, type PaneRoom, type WorkspaceProps, type WorkspaceSide, type WorkspaceView } from "./layout/Workspace";
export {
  HistoryButtons, StatusBar, StatusItem, TitleBar, Toolbar,
  type HistoryButtonsProps, type HistoryPlace, type StatusItemProps, type TitleBarProps, type ToolbarEntry, type ToolbarProps,
} from "./layout/Bars";
export { Split, SplitPanel, type SplitHandle, type SplitLayout, type SplitPanelProps, type SplitProps } from "./layout/Split";
export { ResizeEdge, type ResizeEdgeProps } from "./layout/ResizeEdge";
export { Dock, type DockProps, type DockTab } from "./layout/Dock";
export * from "./layout/dock-model";

export { Sidebar, SidebarAction, SidebarItem, SidebarSection, type SidebarItemProps, type SidebarProps, type SidebarSectionProps } from "./nav/Sidebar";
export { TabList, TabPanel, Tabs, TabStrip, type TabItem, type TabListProps, type TabPanelProps, type TabsProps, type TabStripProps } from "./nav/Tabs";
export {
  Breadcrumbs, Outline, Pagination, Steps,
  type BreadcrumbsProps, type Crumb, type OutlineItem, type OutlineProps, type PaginationProps, type StepItem, type StepsProps,
} from "./nav/Paths";

export { Tree, type TreeHandle, type TreeProps } from "./collections/Tree";
export { changeNode, filterTree, findNode, moveNodes, pathTo, removeNodes, type TreeNode, type TreeTarget } from "./collections/tree-model";
export { List, type ListGroup, type ListHandle, type ListItem, type ListProps, type ListRowState } from "./collections/List";
export type { SelectionMode } from "./collections/selection";

export {
  ContextMenu, hasActions, listening, Menu, MenuAt, Menubar, MenubarMenu, MenuCheckItem, MenuEntries, MenuItem, MenuRadioGroup, MenuRadioItem, MenuSection, MenuSeparator, MenuSub, menuPlace,
  type ContextMenuProps, type MenuAction, type MenuAtProps, type MenuPlace, type MenubarMenuProps, type MenubarProps, type MenuCheckItemProps, type MenuEntry, type MenuEntryList, type MenuItemProps, type MenuOption, type MenuProps, type MenuRadioGroupProps, type MenuRadioItemProps, type MenuSubProps,
} from "./overlay/Menu";
export { ChoiceMenu, MenuButton, useContextMenu, type ChoiceMenuProps, type MenuButtonProps } from "./overlay/MenuButton";
export { HoverCard, Popover, type HoverCardProps, type PopoverProps } from "./overlay/Popover";
export {
  ConfirmDialog, Dialog, DialogClose, Drawer, useConfirm, useDialogClose,
  type CloseRules, type ConfirmDialogProps, type ConfirmOptions, type DialogProps, type DrawerProps,
} from "./overlay/Dialog";

export {
  CommandProvider, CommandScope, MenuCommand, useCommand, useCommandEntries, useCommandRegistry, useCommands, useCommandSnapshot, type CommandProviderProps,
} from "./command/Commands";
export { CommandRegistry, type Bindings, type Command, type CommandRun, type CommandSnapshot, type RegistryOptions } from "./command/registry";
export { CommandPalette, type CommandPaletteProps, type PaletteSource } from "./command/Palette";
export { ShortcutDialog, ShortcutList, ShortcutRecorder, type ShortcutListProps, type ShortcutRecorderProps } from "./command/Shortcuts";
