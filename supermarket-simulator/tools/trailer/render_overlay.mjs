// Playwright from the project (npm i -D playwright) or from the preinstalled tools folder
const { chromium } = await import('playwright').catch(() => import('/opt/node-tools/node_modules/playwright/index.mjs'));
import path from 'node:path';
import { fileURLToPath } from 'node:url';
const SP = path.dirname(fileURLToPath(import.meta.url));
const browser = await chromium.launch({ args: ['--allow-file-access-from-files'] });
const page = await browser.newPage({ viewport: { width: 1080, height: 1920 }, deviceScaleFactor: 1 });
await page.goto('file://' + SP + '/vertical_overlay.html');
await page.evaluate(() => document.fonts.ready);
await page.waitForTimeout(300);
console.log(await page.evaluate(() => [...document.fonts].map((f) => f.family + ':' + f.status).join(', ')));
await page.screenshot({ path: SP + '/vertical_overlay.png', omitBackground: true });
await browser.close();
