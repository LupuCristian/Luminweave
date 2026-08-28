const { defineConfig, devices } = require('@playwright/test');

const baseURL = process.env.LUMINWEAVE_BASE_URL || 'http://127.0.0.1:5178';
const skipWebServer = process.env.LUMINWEAVE_SKIP_WEB_SERVER === '1';
const executablePath = process.env.LUMINWEAVE_BROWSER_PATH;
const publishedRoot = process.env.LUMINWEAVE_PUBLISHED_ROOT;

const webServer = skipWebServer ? undefined : publishedRoot ? {
  command: `python3 -m http.server 5180 --bind 127.0.0.1 --directory "${publishedRoot}"`,
  url: baseURL,
  reuseExistingServer: false,
  timeout: 120_000
} : {
  command: 'dotnet run --project ../../src/Luminweave.Web --configuration Release --no-build --no-launch-profile --urls http://127.0.0.1:5178',
  url: baseURL,
  reuseExistingServer: !process.env.CI,
  timeout: 120_000
};

module.exports = defineConfig({
  testDir: './specs',
  fullyParallel: false,
  forbidOnly: Boolean(process.env.CI),
  retries: process.env.CI ? 1 : 0,
  workers: 1,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL,
    launchOptions: executablePath ? { executablePath } : undefined,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    video: 'retain-on-failure'
  },
  webServer,
  projects: [
    {
      name: 'chromium',
      use: { ...devices['Desktop Chrome'] }
    }
  ]
});
