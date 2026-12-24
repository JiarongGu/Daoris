# Third-party notices

## Orca

The Windows WSL launcher and its argument tests adapt the argument builder, login shell selection and examples from
[Orca's WSL shell helpers](https://github.com/stablyai/orca/tree/3e8ba6e3bf3f1a7e43734eca3e33da6464ec231f/src/shared/shell/wsl)
(`wsl-login-shell-command.ts` and `wsl-login-shell-command.test.ts`). The handling of registration IDs adapts
[Orca's distribution lookup](https://github.com/stablyai/orca/blob/3e8ba6e3bf3f1a7e43734eca3e33da6464ec231f/src/main/wsl/discovery/wsl-distro-registry-id.ts).
The WSL package also adapts [mount table interpretation](https://github.com/stablyai/orca/blob/3e8ba6e3bf3f1a7e43734eca3e33da6464ec231f/src/main/wsl/filesystem/wsl-guest-drive-mountinfo.ts)
and the checkout link convention follows [Orca's worktree links](https://github.com/stablyai/orca/blob/3e8ba6e3bf3f1a7e43734eca3e33da6464ec231f/src/main/wsl/filesystem/wsl-drive-unc-worktree-links.ts).

MIT License

Copyright (c) 2026 Lovecast Inc.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
