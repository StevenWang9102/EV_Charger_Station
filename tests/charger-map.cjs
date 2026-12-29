/* Run with Playwright installed and Fleet.Web running with FleetApi=http://127.0.0.1:15981
   node tests/charger-map.cjs http://127.0.0.1:15982 */
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const http = require('node:http');

async function run(url) {
    const browser = await chromium.launch({ channel: process.env.BROWSER_CHANNEL });
    const api = http.createServer((request, response) => {
        assert.equal(request.url, '/api/v1/chargers');
        response.setHeader('Content-Type', 'application/json');
        response.end(JSON.stringify(['Offline', 'Available', 'Charging', 'Faulted'].map((status, i) => ({
            id: 'EV' + i, name: 'Station ' + i, status, kilowatts: 50,
            latitude: 37.779 + i / 100, longitude: -122.419
        }))));
    });
    try {
        api.listen(15981, '127.0.0.1');
        const page = await browser.newPage({
            permissions: ['geolocation'], geolocation: { latitude: 37.789, longitude: -122.419 }
        });
        page.setDefaultTimeout(12000);
        await page.route('https://tile.openstreetmap.org/**', route => route.abort());
        await page.goto(url);
        await page.getByText('Your location', { exact: false }).first().waitFor();
        const cards = page.locator('aside article');
        await cards.nth(3).waitFor();
        const map = page.locator('.map');
        const bounds = await map.boundingBox();
        assert.ok(bounds.x + bounds.width <= (await cards.first().boundingBox()).x + 1);
        assert.match(await cards.first().innerText(), /Station 1/);
        await page.getByRole('checkbox', { name: /Available only/i }).check();
        await cards.nth(1).waitFor({ state: 'detached' });
        assert.deepEqual(await cards.locator('.status').allTextContents(), ['Available']);
        await cards.getByText('Show on map').click();
        await page.locator('.leaflet-popup').getByText('Station 1').waitFor();
        await page.setViewportSize({ width: 390, height: 844 });
        assert.ok((await cards.first().boundingBox()).y >= (await map.boundingBox()).height);
        assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
        console.log('Charger map checks passed');
    } finally {
        api.close();
        await browser.close();
    }
}
run(process.argv[2]).catch(error => { console.error(error); process.exitCode = 1; });
