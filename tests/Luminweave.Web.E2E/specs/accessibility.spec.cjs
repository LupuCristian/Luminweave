const { test, expect } = require('@playwright/test');

const axePath = require.resolve('axe-core/axe.min.js');

async function seriousViolations(page) {
  await page.addScriptTag({ path: axePath });
  const violations = await page.evaluate(async () => {
    const result = await window.axe.run(document, {
      runOnly: {
        type: 'tag',
        values: ['wcag2a', 'wcag2aa', 'wcag21aa', 'wcag22aa']
      }
    });
    return result.violations
      .filter(item => item.impact === 'serious' || item.impact === 'critical')
      .map(item => ({
        id: item.id,
        impact: item.impact,
        help: item.help,
        targets: item.nodes.map(node => node.target.join(' '))
      }));
  });
  return violations;
}

test('primary routes have no serious automated WCAG violations', async ({ page }) => {
  for (const route of ['/', '/guide', '/settings', '/archive']) {
    await page.goto(route);
    await expect(page.locator('h1')).toBeVisible();
    await expect(await seriousViolations(page), `Accessibility findings on ${route}`).toEqual([]);
  }

  await page.goto('/play');
  await page.getByRole('button', { name: /learn by weaving/i }).click();
  await expect(page.locator('.observation-plate')).toBeVisible();
  await expect(await seriousViolations(page), 'Accessibility findings on the active game').toEqual([]);
});
