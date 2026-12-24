namespace Daoris.Hal;

/// <summary>The variables that say where a common tool is, or where it keeps what it fetched. Every platform hands them on by these names beside its own, so a
/// tool the person keeps elsewhere is found as in direct use. Each holds a folder. One that holds a key, or arguments that can (`JAVA_TOOL_OPTIONS`), is not
/// here, nor one that names an account's home (`CODEX_HOME`): that is for the account's settings to say.</summary>
public static class ToolVariables
{
    /// <summary>No two differ by case alone, since a system can take those for one.</summary>
    public static IReadOnlyList<string> Names { get; } =
    [
        "JAVA_HOME", "JDK_HOME", "MAVEN_HOME", "M2_HOME", "GRADLE_HOME", "GRADLE_USER_HOME", "ANT_HOME", "SDKMAN_DIR",
        "ANDROID_HOME", "ANDROID_SDK_ROOT", "ANDROID_USER_HOME", "ANDROID_AVD_HOME", "ANDROID_NDK_HOME", "ANDROID_NDK_ROOT",
        "DOTNET_ROOT", "DOTNET_ROOT(x86)", "DOTNET_ROOT_X64", "DOTNET_ROOT_ARM64", "DOTNET_CLI_HOME", "NUGET_PACKAGES", "VCPKG_ROOT",
        "GOROOT", "GOPATH", "GOBIN", "GOCACHE", "GOMODCACHE", "CARGO_HOME", "RUSTUP_HOME",
        "PNPM_HOME", "NVM_DIR", "NVM_HOME", "NVM_SYMLINK", "VOLTA_HOME", "FNM_DIR", "COREPACK_HOME", "YARN_CACHE_FOLDER", "BUN_INSTALL", "DENO_INSTALL", "DENO_DIR",
        "PLAYWRIGHT_BROWSERS_PATH", "PYENV", "PYENV_ROOT", "PYENV_HOME", "PIPX_HOME", "PIPX_BIN_DIR", "POETRY_HOME", "WORKON_HOME",
        "UV_CACHE_DIR", "UV_PYTHON_INSTALL_DIR", "UV_TOOL_DIR", "UV_TOOL_BIN_DIR", "GEM_HOME", "GEM_PATH", "RBENV_ROOT", "COMPOSER_HOME",
        "ASDF_DIR", "ASDF_DATA_DIR", "MISE_DATA_DIR", "HOMEBREW_PREFIX", "CUDA_PATH", "CUDA_HOME", "VULKAN_SDK", "EMSDK",
        "XDG_CONFIG_HOME", "XDG_DATA_HOME", "XDG_STATE_HOME", "XDG_CACHE_HOME",
    ];
}
