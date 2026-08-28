const { test, expect } = require('@playwright/test');

test('the published PWA starts and resumes a weave without a network', async ({ page, context }) => {
  test.skip(process.env.LUMINWEAVE_OFFLINE_BUILD !== '1', 'Runs only against published PWA assets.');

  await page.goto('/');
  await expect(page.locator('.hero')).toBeVisible();

  await page.evaluate(async () => {
    await navigator.serviceWorker.ready;
  });
  await page.reload();
  await expect.poll(() => page.evaluate(() => Boolean(navigator.serviceWorker.controller))).toBe(true);

  await context.setOffline(true);
  await page.goto('/play');
  await page.getByRole('button', { name: /learn by weaving/i }).click();
  await expect(page.locator('.observation-plate')).toBeVisible();

  await page.reload();
  await expect(page.locator('.observation-plate')).toBeVisible();
  await expect(page.locator('.run-facts div').first().locator('strong')).toContainText('0');

  await context.setOffline(false);
});
