/// Hands the person a file through the platform's own download, once its bytes are here.
export function saveFile(name: string, bytes: Blob) {
  const link = document.createElement("a"), address = URL.createObjectURL(bytes);
  link.href = address;
  link.download = name;
  link.click();
  setTimeout(() => URL.revokeObjectURL(address), 60_000);
}
