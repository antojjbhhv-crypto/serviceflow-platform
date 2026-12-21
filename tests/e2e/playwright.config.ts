import { defineConfig } from '@playwright/test';
export default defineConfig({
  testDir: '.',
  timeout: 120000,
  use: { baseURL: process.env.SERVICEFLOW_URL ?? 'http://localhost:8088', headless: true }
});
