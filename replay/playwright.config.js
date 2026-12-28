import { defineConfig } from '@playwright/test';

const port = 8099;
const python = process.platform === 'win32' ? 'python' : 'python3';

export default defineConfig({
  testDir: 'tests/browser',
  fullyParallel: true,
  forbidOnly: Boolean(process.env.CI),
  reporter: 'list',
  use: { baseURL: `http://127.0.0.1:${port}/OpsPilot-AI/`, browserName: 'chromium' },
  webServer: {
    command: `node build.mjs && ${python} -m http.server ${port} --bind 127.0.0.1 --directory .preview`,
    stderr: 'ignore',
    url: `http://127.0.0.1:${port}/OpsPilot-AI/`
  }
});
