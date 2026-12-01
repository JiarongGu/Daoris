import { useFileDialogs } from "@shenora/react";

/// Shenora's folder dialog, where the shell offers one: `pick` resolves with the folder the owner chose, or nothing when they cancelled.
export function useFolderPicker(): { can: boolean; pick: () => Promise<string | undefined> } {
  const { dialogs, canPickFolder } = useFileDialogs();
  return {
    can: canPickFolder,
    pick: async () => {
      const chosen = await dialogs.openFolder();
      return chosen.success ? chosen.filePath : undefined;
    },
  };
}
