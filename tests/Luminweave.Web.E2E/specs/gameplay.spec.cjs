const { test, expect } = require('@playwright/test');

async function resetLocalProfile(page) {
  await page.goto('/');
  await page.evaluate(async () => {
    localStorage.clear();
    for (const registration of await navigator.serviceWorker?.getRegistrations?.() ?? []) {
      await registration.unregister();
    }
  });
}

async function currentTurn(page) {
  const text = await page.locator('.run-facts div').first().locator('strong').innerText();
  return Number.parseInt(text, 10);
}

async function rotateTo(page, target) {
  for (let attempt = 0; attempt < 6; attempt += 1) {
    const degrees = Number.parseInt(await page.locator('.rotation-readout').innerText(), 10);
    if (degrees / 60 === target) return;
    await page.getByRole('button', { name: /rotate clockwise/i }).click();
  }

  throw new Error(`Could not rotate the current fragment to ${target * 60} degrees.`);
}

async function place(page, q, r) {
  const before = await currentTurn(page);
  const cell = page.locator(`.hex-cell.is-empty[data-q="${q}"][data-r="${r}"]`);

  await cell.click();
  if (await currentTurn(page) === before) {
    const confirm = page.locator('.confirm-place');
    await expect(confirm).toBeVisible();
    await confirm.click();
  }

  await expect.poll(() => currentTurn(page)).toBe(before + 1);
}

async function placeAnyLegal(page) {
  const before = await currentTurn(page);
  const coordinates = await page.locator('.hex-cell.is-empty').evaluateAll(nodes =>
    nodes.map(node => ({ q: node.dataset.q, r: node.dataset.r })));

  for (const { q, r } of coordinates) {
    const cell = page.locator(`.hex-cell.is-empty[data-q="${q}"][data-r="${r}"]`);
    await cell.click();
    if (await currentTurn(page) > before) return;

    const confirm = page.locator('.confirm-place');
    if (await confirm.isVisible()) {
      await confirm.click();
      await expect.poll(() => currentTurn(page)).toBe(before + 1);
      return;
    }
  }

  throw new Error(`No legal placement was found after turn ${before}.`);
}

test.beforeEach(async ({ page }) => {
  await resetLocalProfile(page);
});

test('curated tutorial resolves four fragments, undoes, and resumes deterministically', async ({ page }) => {
  await page.goto('/play');
  await page.getByRole('button', { name: /learn by weaving/i }).click();
  await expect(page.locator('.observation-plate')).toBeVisible();

  await expect(page.locator('.hex-cell[tabindex="0"]')).toHaveCount(1);
  await expect(page.locator('.hex-cell[tabindex="-1"]')).toHaveCount(18);
  await expect(page.locator('.hex-cell[tabindex="0"]')).toBeFocused();
  const directionVectors = await page.locator('.observation-plate').evaluate(plate => {
    const centerOf = (q, r) => {
      const box = plate.querySelector(`[data-q="${q}"][data-r="${r}"]`).getBoundingClientRect();
      return { x: box.left + box.width / 2, y: box.top + box.height / 2 };
    };
    const center = centerOf(0, 0);
    return [centerOf(1, 0), centerOf(0, 1), centerOf(0, -1)].map(point => ({
      x: point.x - center.x,
      y: point.y - center.y
    }));
  });
  expect(Math.abs(directionVectors[0].y)).toBeLessThan(1);
  expect(directionVectors[0].x).toBeGreaterThan(0);
  expect(directionVectors[1].x).toBeGreaterThan(0);
  expect(directionVectors[1].y).toBeGreaterThan(0);
  expect(directionVectors[2].x).toBeLessThan(0);
  expect(directionVectors[2].y).toBeLessThan(0);
  const initialFocusedLabel = await page.locator(':focus').getAttribute('aria-label');
  const scrollBeforeArrow = await page.evaluate(() => window.scrollY);
  await page.keyboard.press('ArrowRight');
  await expect.poll(() => page.locator(':focus').getAttribute('aria-label')).not.toBe(initialFocusedLabel);
  await expect.poll(() => page.evaluate(() => window.scrollY)).toBe(scrollBeforeArrow);

  await page.getByRole('button', { name: /start over/i }).focus();
  await page.keyboard.press('e');
  await expect(page.locator('.rotation-readout')).toHaveText('0°');

  await rotateTo(page, 1);
  await place(page, 0, -1);
  await rotateTo(page, 3);
  await place(page, 1, -1);
  await rotateTo(page, 0);
  await place(page, 1, -2);

  await expect(page.locator('.run-facts div').nth(1).locator('strong')).toHaveText('4');
  await expect(page.getByText(/recognition travelled through 2 waves/i)).toBeVisible();
  await expect(page.locator('.guide-note')).toHaveCount(0);
  await expect(page.locator('.request-card')).toBeVisible();

  await page.getByRole('button', { name: /undo placement/i }).click();
  await expect.poll(() => currentTurn(page)).toBe(2);
  await place(page, 1, -2);
  await page.reload();

  await expect.poll(() => currentTurn(page)).toBe(3);
  await expect(page.locator('.run-facts div').nth(1).locator('strong')).toHaveText('4');
});

test('settings persist locally and 320px layouts do not overflow', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 700 });

  for (const path of ['/', '/guide', '/settings', '/archive']) {
    await page.goto(path);
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1)).toBe(true);
  }

  await page.goto('/settings');
  await page.getByLabel('High contrast').check();
  await expect.poll(() => page.evaluate(() => document.documentElement.dataset.highContrast)).toBe('true');
  await page.reload();
  await expect(page.getByLabel('High contrast')).toBeChecked();
});

test('a full expedition is archived and its exact starting state can be revisited', async ({ page }) => {
  await page.addInitScript(() => {
    Object.defineProperty(navigator, 'share', {
      configurable: true,
      value: async payload => {
        globalThis.__luminweaveSharedPayload = payload;
      }
    });
  });
  await page.goto('/play');
  await page.getByRole('button', { name: /learn by weaving/i }).click();

  while (await currentTurn(page) < 12) {
    await placeAnyLegal(page);
  }

  await expect(page.locator('.completion-panel')).toBeVisible();
  await expect(page.locator('#completion-title')).toBeFocused();
  await page.locator('.hex-cell[tabindex="0"]').focus();
  await page.keyboard.press('u');
  await expect.poll(() => currentTurn(page)).toBe(12);
  await expect(page.locator('.completion-panel')).toBeVisible();
  await page.getByRole('button', { name: /share summary/i }).click();
  await expect(page.locator('.share-message')).toHaveText('Shared.');
  const sharedPayload = await page.evaluate(() => globalThis.__luminweaveSharedPayload);
  expect(sharedPayload.title).toMatch(/Luminweave/);
  expect(sharedPayload.text).toMatch(/Seed [0-9A-F]{16}\./);

  await page.getByRole('button', { name: /weave from this heirloom/i }).click();
  await expect.poll(() => currentTurn(page)).toBe(0);
  await expect(page.locator('.share-message')).toHaveCount(0);
  while (await currentTurn(page) < 12) {
    await placeAnyLegal(page);
  }
  await expect(page.locator('.completion-panel')).toBeVisible();
  await expect(page.locator('.share-message')).toHaveCount(0);

  await page.getByRole('link', { name: /open archive/i }).click();
  await expect(page.locator('.specimen-card')).toHaveCount(2);
  await expect(page.getByText(/exact starting state saved/i).first()).toBeVisible();

  await page.getByRole('button', { name: /revisit exact seed/i }).first().click();
  await expect(page.locator('.observation-plate')).toBeVisible();
  await expect.poll(() => currentTurn(page)).toBe(0);
});

test('play continues with an honest warning when local storage is denied', async ({ page }) => {
  await page.addInitScript(() => {
    Storage.prototype.setItem = () => {
      throw new DOMException('Storage disabled for test', 'SecurityError');
    };
    Storage.prototype.removeItem = () => {
      throw new DOMException('Storage disabled for test', 'SecurityError');
    };
  });

  await page.goto('/play');
  await page.getByRole('button', { name: /learn by weaving/i }).click();

  await expect(page.locator('.observation-plate')).toBeVisible();
  await expect(page.getByRole('status').filter({ hasText: /blocked local saving/i })).toBeVisible();
});

test('unreadable archive data is disclosed and never overwritten', async ({ page }) => {
  const profileKey = 'luminweave:v1:profile';
  await page.evaluate(key => localStorage.setItem(key, '{not-valid-json'), profileKey);

  await page.goto('/archive');
  await expect(page.getByRole('heading', { name: /existing archive data could not be read safely/i })).toBeVisible();
  await expect(page.getByRole('status').filter({ hasText: /will not overwrite/i })).toBeVisible();
  await expect(page.locator('.archive-totals')).toHaveCount(0);

  await page.getByRole('link', { name: /return to the weave/i }).click();
  await page.getByRole('button', { name: /learn by weaving/i }).click();
  await expect(page.locator('.observation-plate')).toBeVisible();
  await expect.poll(() => page.evaluate(key => localStorage.getItem(key), profileKey)).toBe('{not-valid-json');
  await expect.poll(() => page.evaluate(() => localStorage.getItem('luminweave:v1:expedition'))).toBeNull();
});
