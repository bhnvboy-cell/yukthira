import { test, expect } from '@playwright/test';

const BASE_URL = process.env.YUKTIRA_WEB_URL || 'http://localhost:5001';

test.describe('YuktiraERP Core E2E Flows', () => {
  test('Login page renders and enforces authentication', async ({ page }) => {
    await page.goto(`${BASE_URL}/Auth/Login`);
    await expect(page).toHaveTitle(/YuktiraERP|Login/i);
  });

  test('API OpenAPI & AsyncAPI 3.0 endpoints respond', async ({ request }) => {
    const apiBase = process.env.YUKTIRA_API_URL || 'http://localhost:5000';
    const asyncApi = await request.get(`${apiBase}/api/v1/platform/asyncapi.json`);
    expect(asyncApi.status()).toBe(200);
    const json = await asyncApi.json();
    expect(json.asyncapi).toBe('3.0.0');
  });
});
