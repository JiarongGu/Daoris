import "./browser.ts";
import { storybookTest } from "@storybook/addon-vitest/vitest-plugin";
import { playwright } from "@vitest/browser-playwright";
import { defineConfig } from "vitest/config";

export default defineConfig({
  test: {
    maxWorkers: 2,
    projects: [
      { test: { name: "unit", include: ["tests/*.test.ts"] } },
      {
        extends: true,
        plugins: [storybookTest({ configDir: import.meta.dirname + "/.storybook" })],
        optimizeDeps: { include: ["react/jsx-dev-runtime"] },
        test: { name: "stories", globalSetup: ["./browser.ts"], browser: { enabled: true, headless: true, provider: playwright(), instances: [{ browser: "chromium" }], viewport: { width: 1280, height: 900 } } },
      },
    ],
  },
});
