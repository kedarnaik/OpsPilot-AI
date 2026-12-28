import { readFileSync } from 'node:fs';
import { expect, test as base } from '@playwright/test';

// Every test also fails on a script error or any request that leaves the replay's own folder.
const test = base.extend({
  page: async ({ page, baseURL }, use) => {
    const problems = [];
    page.on('pageerror', e => problems.push(e.message));
    page.on('request', r => { if (!r.url().startsWith(baseURL) && !/^(data|blob):/.test(r.url())) problems.push(`outside request: ${r.url()}`); });
    await page.clock.install({ time: 0 });
    await page.clock.pauseAt(1000);
    await use(page);
    expect(problems).toEqual([]);
  }
});

const button = (page, name) => page.getByRole('button', { name, exact: true });
const vehicle = (page, id) => page.getByRole('list', { name: 'Vehicles' }).getByRole('button', { name: id });
const alerts = page => page.locator('#alerts button');
const note = page => page.getByLabel('Comment or resolution note');
const open = async page => { await page.goto(''); await expect(button(page, 'Start fault replay')).toBeVisible(); };
const steps = async (page, n) => { for (let i = 0; i < n; i++) await button(page, 'Step').click(); };

test('starts healthy, without naming the faulty vehicle or showing later readings', async ({ page }) => {
  await open(page);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('One of five warehouse vehicles is developing a fault. Can you find it?');
  await expect(page.getByText('Simulated data', { exact: true })).toBeVisible();
  await expect(page.locator('#vehicles .status')).toHaveText(Array(5).fill('Normal'));
  await expect(page.locator('main')).not.toContainText(/faulty vehicle is|72|87/);
  await vehicle(page, 'AMR-004').click();
  await expect(page.locator('#vehicle .point')).toHaveCount(1);
  await expect(page.locator('#vehicle')).toContainText('56 °C');
});

test('full investigation: escalation, evidence, workflow, report and download', async ({ page }) => {
  await open(page);
  await button(page, 'Start fault replay').click();
  await page.clock.runFor(10_100);
  await expect(page.locator('#time')).toHaveText('00:10');
  await expect(alerts(page)).toHaveCount(0);
  await vehicle(page, 'AMR-004').click();
  await button(page, 'Flag AMR-004 as faulty').click();
  await expect(page.locator('#flagResult')).toContainText('has not crossed a limit so far');

  await page.clock.runFor(5000);
  await expect(alerts(page)).toHaveCount(1);
  await expect(page.locator('#flagResult')).toContainText('You found it. You flagged AMR-004 at 00:10, and its first alert was at 00:15.');
  await alerts(page).first().click();
  await expect(page.locator('#evidence')).toContainText('EV-AMR-004-S03-TEMP');
  for (const text of ['AMR-004', '00:15', '72 °C', '70 °C (warning)', 'Fixed threshold', 'INC-001']) await expect(page.locator('#evidence')).toContainText(text);
  await expect(button(page, 'Resume')).toBeVisible();

  await button(page, 'Resume').click();
  await page.clock.runFor(5000);
  await expect(alerts(page)).toHaveCount(2);
  await expect(page.locator('#incident')).toContainText('Critical');
  await page.clock.runFor(5000);
  await expect(alerts(page)).toHaveCount(3);
  await expect(alerts(page).last()).toContainText('Stop/retry count');
  await expect(page.locator('#incidentId')).toHaveText('INC-001');
  await expect(page.locator('#incident')).toContainText('does not mean the problems share a cause');

  await button(page, 'Close').click();
  await expect(page.locator('#workError')).toHaveText('Cannot close an incident that is OPEN.');
  await expect(page.locator('#incident [aria-current]')).toHaveText('Open');
  await button(page, 'Acknowledge').click();
  await button(page, 'Start investigation').click();
  await alerts(page).last().click();
  await button(page, 'Cite selected evidence').click();
  await expect(note(page)).toHaveValue('EV-AMR-004-S05-STOPS ');
  await button(page, 'Add comment').click();
  await button(page, 'Resume').click();
  await page.clock.runFor(60_000);
  await expect(button(page, 'Recording ended')).toBeDisabled();
  await expect(page.locator('#occurrences')).toHaveText('7 flagged readings');

  await button(page, 'Resolve').click();
  await expect(page.locator('#workError')).toContainText('Resolution notes are required');
  await expect(page.locator('#incident [aria-current]')).toHaveText('Investigating');
  const unsafe = '<img src=x onerror="document.title=1"> cooled down';
  await note(page).fill(unsafe);
  await button(page, 'Resolve').click();
  await button(page, 'Close').click();
  await expect(page.locator('#incident [aria-current]')).toHaveText('Closed');
  await expect(note(page)).toBeDisabled();
  await expect(page.locator('#report')).toContainText(unsafe);
  await expect(page.locator('main img')).toHaveCount(0);
  await expect(page).toHaveTitle('Fault Replay - OpsPilot AI');

  const [download] = await Promise.all([page.waitForEvent('download'), button(page, 'Download report (JSON)').click()]);
  const report = JSON.parse(readFileSync(await download.path(), 'utf8'));
  expect(report.simulatedData).toBe(true);
  expect(report.incidents[0]).toMatchObject({ id: 'INC-001', vehicle: 'AMR-004', state: 'CLOSED', peakSeverity: 'CRITICAL', occurrences: 7, resolutionNote: unsafe });
  expect(report.incidents[0].evidence).toHaveLength(3);
  expect(report.comparison.alternative.firstWarning).toBe(10);
  expect(page.url()).toMatch(/\/OpsPilot-AI\/$/);
});

test('what-if comparison unlocks at the end and matches the reviewed numbers', async ({ page }) => {
  await open(page);
  await expect(page.locator('#whatIf')).toBeHidden();
  await steps(page, 12);
  await expect(page.locator('#whatIfTable tbody tr')).toHaveText([
    'First warning00:1500:10', 'First critical temperature00:2000:20', 'Warning time before critical5 s10 s',
    'Flagged readings78', 'Stored evidence33', 'Incidents opened11'
  ]);
  const flagged = page.locator('#whatIfChart .point.warning, #whatIfChart .point.critical');
  await expect(flagged).toHaveCount(7);
  await page.getByLabel('65°C (alternative)').check();
  await expect(flagged).toHaveCount(8);
  await expect(page.locator('#takeaway')).toHaveText('This setting gave 5 seconds of additional warning and one extra flagged reading. The vehicle reached critical temperature at the same time.');
  await expect(page.locator('#occurrences')).toHaveText('7 flagged readings');
});

test('alert storm: four flagged readings, two evidence records, one incident', async ({ page }) => {
  await open(page);
  await page.getByLabel('Scenario').selectOption('alert-storm');
  await expect(page.locator('#end')).toHaveText('00:20');
  await steps(page, 4);
  await expect(page.locator('#occurrences')).toHaveText('4 flagged readings');
  await expect(alerts(page)).toHaveCount(2);
  await expect(page.locator('#incidentId')).toHaveText('INC-001');
  await expect(page.locator('#whatIfTable')).toContainText('Not reached');
});

test('pause freezes time, and 5x speed skips nothing', async ({ page }) => {
  await open(page);
  await button(page, 'Start fault replay').click();
  await page.clock.runFor(3000);
  await button(page, 'Pause').click();
  const shown = await page.locator('#time').textContent();
  await page.clock.runFor(30_000);
  await expect(page.locator('#time')).toHaveText(shown);
  await page.getByLabel('Speed').selectOption('5');
  await button(page, 'Resume').click();
  await page.clock.runFor(12_000);
  await expect(button(page, 'Recording ended')).toBeVisible();
  await expect(page.locator('#occurrences')).toHaveText('7 flagged readings');
  await expect(alerts(page)).toHaveCount(3);
});

test('looking back is read-only and keeps the later work', async ({ page }) => {
  await open(page);
  await steps(page, 5);
  await button(page, 'Acknowledge').click();
  await note(page).fill('half-written');
  const scrub = page.getByLabel('Look back through the recording');
  await scrub.fill('15');
  await expect(page.locator('#past')).toBeVisible();
  await expect(alerts(page)).toHaveCount(1);
  await expect(page.locator('#incident [aria-current]')).toHaveText('Open');
  for (const name of ['Step', 'Investigate', 'Add comment'].map(n => n === 'Investigate' ? 'Start investigation' : n)) await expect(button(page, name)).toBeDisabled();
  await button(page, 'Return to latest').click();
  await expect(page.locator('#incident [aria-current]')).toHaveText('Acknowledged');
  await expect(page.locator('#occurrences')).toHaveText('3 flagged readings');
  await expect(note(page)).toHaveValue('half-written');
  await scrub.fill('60');
  await expect(page.locator('#past')).toBeHidden();
  await expect(page.locator('#time')).toHaveText('00:25');
});

test('reset and scenario changes warn before losing notes', async ({ page }) => {
  await open(page);
  await steps(page, 3);
  await note(page).fill('keep me');
  await button(page, 'Reset').click();
  await button(page, 'Keep my work').click();
  await expect(note(page)).toHaveValue('keep me');
  await page.getByLabel('Scenario').selectOption('alert-storm');
  await page.keyboard.press('Escape');
  await expect(page.getByLabel('Scenario')).toHaveValue('motor-fault');
  await button(page, 'Reset').click();
  await button(page, 'Discard and continue').click();
  await expect(page.locator('#time')).toHaveText('00:00');
  await expect(note(page)).toBeHidden();
  await expect(alerts(page)).toHaveCount(0);
  await steps(page, 3);
  await expect(page.locator('#occurrences')).toHaveText('1 flagged reading');
  await button(page, 'Reset').click();
  await expect(page.locator('#time')).toHaveText('00:00');
});

test('the whole job can be done by keyboard, with focus kept while playing', async ({ page }) => {
  await open(page);
  const press = async (locator, key = 'Enter') => { await locator.focus(); await page.keyboard.press(key); };
  await press(button(page, 'Start fault replay'));
  await press(vehicle(page, 'AMR-004'), 'Space');
  await page.clock.runFor(15_100);
  await expect(vehicle(page, 'AMR-004')).toBeFocused();
  await press(alerts(page).first());
  await expect(page.locator('#evidence')).toBeFocused();
  await press(button(page, 'Acknowledge'));
  await press(button(page, 'Start investigation'));
  await note(page).focus();
  await page.keyboard.type('Checked by keyboard');
  await press(button(page, 'Resolve'));
  await press(button(page, 'Close'));
  await expect(page.locator('#incident [aria-current]')).toHaveText('Closed');
});

test('works with the AI assistant unavailable', async ({ page }) => {
  await open(page);
  await expect(page.getByRole('heading', { name: 'AI assistant: unavailable' })).toBeVisible();
  await steps(page, 12);
  await alerts(page).first().click();
  await expect(page.locator('#evidence')).toContainText('Fixed threshold');
  await expect(button(page, 'Download report (JSON)')).toBeVisible();
});

test('a missing or malformed recording shows an error that can be retried', async ({ page }) => {
  await page.route('**/motor-fault.json', r => r.fulfill({ status: 404 }));
  await page.goto('');
  await expect(page.getByRole('alert')).toContainText('could not be loaded (HTTP 404)');
  await expect(page.locator('#replay')).toBeHidden();
  await page.unroute('**/motor-fault.json');
  await page.route('**/motor-fault.json', r => r.fulfill({ json: { version: 9 } }));
  await button(page, 'Try again').click();
  await expect(page.getByRole('alert')).toContainText('Unsupported recording version: 9');
  await page.unroute('**/motor-fault.json');
  await button(page, 'Try again').click();
  await expect(button(page, 'Start fault replay')).toBeVisible();
});

for (const [name, width, height] of [['mobile', 375, 812], ['desktop', 1280, 900]]) test(`${name} layout has no overflow and reachable controls`, async ({ page }) => {
  await page.setViewportSize({ width, height });
  await open(page);
  const start = await button(page, 'Start fault replay').boundingBox();
  expect(start.y + start.height).toBeLessThan(height);
  await vehicle(page, 'AMR-004').click();
  await steps(page, 12);
  await alerts(page).first().click();
  expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBe(0);
  const small = await page.locator('button:visible, select:visible').evaluateAll(all => all.filter(b => b.getBoundingClientRect().height < 44).map(b => b.textContent));
  expect(small).toEqual([]);
});
