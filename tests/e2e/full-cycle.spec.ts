import { expect, test } from '@playwright/test';

test('ServiceFlow full service cycle', async ({ page }) => {
  const tag = Date.now().toString(36);
  const customer = `E2E Customer ${tag}`;
  const asset = `E2E Laptop ${tag}`;
  const serial = `E2E-SN-${tag}`;

  await page.goto('/');
  await expect(page.getByRole('heading', { name: 'ServiceFlow' })).toBeVisible();
  await page.getByLabel('User name').fill(process.env.SERVICEFLOW_ADMIN ?? 'admin');
  await page.getByLabel('Password').fill(process.env.SERVICEFLOW_PASSWORD ?? '');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByRole('heading', { name: 'Dashboard' })).toBeVisible();

  // Customer
  await page.getByRole('button', { name: 'Customers' }).click();
  await expect(page.getByRole('heading', { name: 'Customers' })).toBeVisible();
  await page.getByPlaceholder('Company name').fill(customer);
  await page.getByPlaceholder('Contact person').fill('E2E Contact');
  await page.getByPlaceholder('Phone').fill('+15550101');
  await page.getByPlaceholder('Email').fill(`e2e-${tag}@example.test`);
  await page.getByPlaceholder('Address').fill('E2E Street 1');
  await page.getByRole('button', { name: 'Add customer' }).click();
  await expect(page.getByRole('cell', { name: customer, exact: true })).toBeVisible();

  // Equipment
  await page.getByRole('button', { name: 'Equipment' }).click();
  await expect(page.getByRole('heading', { name: 'Equipment' })).toBeVisible();
  const equipmentSelects = page.locator('form.inline select');
  await equipmentSelects.nth(0).selectOption({ label: customer });
  await page.getByPlaceholder('Equipment name').fill(asset);
  await page.getByPlaceholder('Manufacturer').fill('E2E Maker');
  await page.getByPlaceholder('Model').fill('E2E-1');
  await page.getByPlaceholder('Serial number').fill(serial);
  await page.getByPlaceholder('Location').fill('E2E Lab');
  await page.getByRole('button', { name: 'Register equipment' }).click();
  await expect(page.getByRole('cell', { name: serial, exact: true })).toBeVisible();

  // Request -> triage -> work order
  await page.getByRole('button', { name: 'Requests' }).click();
  await expect(page.getByRole('heading', { name: 'Requests' })).toBeVisible();
  const requestSelects = page.locator('form.inline select');
  await requestSelects.nth(0).selectOption({ label: customer });
  await requestSelects.nth(1).selectOption({ label: `${asset} (${serial})` });
  await page.getByPlaceholder('Problem description').fill('E2E full cycle repair');
  await page.getByRole('button', { name: 'Create request' }).click();
  await expect(page.getByRole('cell', { name: 'New', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Triage' }).click();
  await expect(page.getByRole('cell', { name: 'Triaged', exact: true })).toBeVisible();
  await page.getByLabel('Technician for new work orders').selectOption({ label: 'E2E Technician' });
  await page.getByRole('button', { name: 'Create order & accept' }).click();
  await expect(page.getByRole('cell', { name: 'Accepted', exact: true })).toBeVisible();

  // Work order full lifecycle
  await page.getByRole('button', { name: 'Work orders' }).click();
  await expect(page.getByRole('heading', { name: 'Work orders' })).toBeVisible();
  await page.getByRole('button', { name: 'Start diagnosis' }).click();
  await expect(page.getByRole('button', { name: 'Save estimate' })).toBeVisible();
  await page.getByPlaceholder('Diagnosis').fill('E2E diagnosis');
  const costInputs = page.locator('.order-actions input[type=number]');
  await costInputs.nth(0).fill('100');
  await costInputs.nth(1).fill('50');
  await page.getByRole('button', { name: 'Save estimate' }).click();
  await expect(page.getByRole('button', { name: 'Approve' })).toBeVisible();
  await page.getByRole('button', { name: 'Approve' }).click();
  await expect(page.getByRole('button', { name: 'Schedule' })).toBeVisible();
  await page.getByRole('button', { name: 'Schedule' }).click();
  await expect(page.getByRole('button', { name: 'Start', exact: true })).toBeVisible();
  await page.getByRole('button', { name: 'Start', exact: true }).click();
  await expect(page.getByPlaceholder('Repair result')).toBeVisible();
  await page.getByPlaceholder('Repair result').fill('E2E repaired');
  await page.locator('.order-actions input[type=number]').last().fill('30');
  await page.getByRole('button', { name: 'Complete' }).click();
  await expect(page.getByRole('button', { name: 'Pass QC' })).toBeVisible();
  await page.getByRole('button', { name: 'Pass QC' }).click();
  await expect(page.getByRole('button', { name: 'Deliver' })).toBeVisible();
  await page.getByRole('button', { name: 'Deliver' }).click();
  await expect(page.getByRole('cell', { name: 'Delivered', exact: true })).toBeVisible();
});
