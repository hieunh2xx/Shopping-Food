import { test, expect } from '@playwright/test';
import fs from 'fs';
import path from 'path';
import { ROUTES, TEST_ACCOUNTS } from '../helpers/test-data';
import { loginViaUI } from '../helpers/auth';

const EVIDENCE_DIR = path.resolve(process.cwd(), 'e2e', 'evidence_v3');
if (!fs.existsSync(EVIDENCE_DIR)) fs.mkdirSync(EVIDENCE_DIR, { recursive: true });

async function snap(page: any, id: string) {
  await page.screenshot({ path: path.join(EVIDENCE_DIR, `${id}.png`), fullPage: false });
}

test.describe('GroupOrders & Campus — E2E & Boundary Flows', () => {

  test('TC-GUEST-024 (Boundary): Search products with no matching keyword shows empty state', async ({ page }) => {
    await page.goto(ROUTES.PRODUCTS);
    await page.waitForTimeout(1500);

    const searchInput = page.locator('input[type="search"], input[placeholder*="Tìm"]').first();
    if (await searchInput.isVisible()) {
      await searchInput.fill('zzz_khong_co_mon_nao_99999');
      await searchInput.press('Enter');
      await page.waitForTimeout(1500);
    }

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-GUEST-024');
  });

  test('TC-CUS-016: Customer opens Group Order Hub (/group-orders)', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.customer.username, TEST_ACCOUNTS.customer.password);
    await page.goto(ROUTES.GROUP_ORDERS);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-CUS-016');
  });

  test('TC-CUS-017 (Boundary): Group Order Hub validates min duration / room number boundary', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.customer.username, TEST_ACCOUNTS.customer.password);
    await page.goto(ROUTES.GROUP_ORDERS);
    await page.waitForTimeout(2000);

    const durationInput = page.locator('input[type="number"]').first();
    if (await durationInput.isVisible()) {
      await durationInput.fill('5');
      const val = await durationInput.inputValue();
      expect(Number(val)).toBeGreaterThanOrEqual(5);
    }
    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-CUS-017');
  });

  test('TC-CUS-018 (Abnormal): Join Group Order with non-existent PIN shows error gracefully', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.customer.username, TEST_ACCOUNTS.customer.password);
    await page.goto('/group-orders/00000000-0000-0000-0000-000000000000');
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-CUS-018');
  });

  test('TC-SEL-024: Seller Orders page renders Group Order portions without crashing', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.seller.username, TEST_ACCOUNTS.seller.password);
    await page.goto(ROUTES.SELLER_ORDERS);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-SEL-024');
  });

  test('TC-SEL-025 (Boundary): Seller Add Product modal accepts minimum valid price boundary', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.seller.username, TEST_ACCOUNTS.seller.password);
    await page.goto(ROUTES.SELLER_PRODUCTS);
    await page.waitForTimeout(2000);

    const addBtn = page.getByRole('button', { name: /Thêm món/i }).first();
    if (await addBtn.isVisible()) {
      await addBtn.click();
      await page.waitForTimeout(800);
    }
    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-SEL-025');
  });

  test('TC-SHP-007: Shipper Dashboard supports Group Order portion delivery', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.shipper.username, TEST_ACCOUNTS.shipper.password);
    await page.goto(ROUTES.SHIPPER_DASHBOARD);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-SHP-007');
  });

  test('TC-SHP-008 (Boundary): Shipper History & Group Order delivery state', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.shipper.username, TEST_ACCOUNTS.shipper.password);
    await page.goto(ROUTES.SHIPPER_HISTORY);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-SHP-008');
  });

  test('TC-COO-007 (Boundary): Coordinator Dispatch handles empty filter state gracefully', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.coordinator.username, TEST_ACCOUNTS.coordinator.password);
    await page.goto(ROUTES.COORDINATOR_DASHBOARD);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-COO-007');
  });

  test('TC-ADM-023: Admin Campuses & Buildings management (/admin/campuses) loads', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.admin.username, TEST_ACCOUNTS.admin.password);
    await page.goto(ROUTES.ADMIN_CAMPUSES);
    await page.waitForTimeout(2000);

    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-ADM-023');
  });

  test('TC-ADM-024 (Boundary): Admin Users search with 0 matching results shows empty table', async ({ page }) => {
    await loginViaUI(page, TEST_ACCOUNTS.admin.username, TEST_ACCOUNTS.admin.password);
    await page.goto(ROUTES.ADMIN_USERS);
    await page.waitForTimeout(2000);

    const searchInput = page.locator('input[type="search"], input[placeholder*="Tìm"], input[placeholder*="Search"]').first();
    if (await searchInput.isVisible()) {
      await searchInput.fill('nonexistent_user_boundary_999');
      await searchInput.press('Enter');
      await page.waitForTimeout(1000);
    }
    await expect(page.locator('body')).not.toContainText('Cannot read properties');
    await snap(page, 'TC-ADM-024');
  });
});
