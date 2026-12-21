import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

function jsonResponse(payload: unknown, status = 200): Response {
  return new Response(JSON.stringify(payload), {
    status,
    headers: { 'Content-Type': 'application/json' }
  });
}

describe('API client', () => {
  let fetchMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.resetModules();
    fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('sends GET requests with JSON accept and cookie credentials', async () => {
    fetchMock.mockResolvedValueOnce(jsonResponse({ value: 42 }));
    const { api } = await import('./api');

    await expect(api<{ value: number }>('/api/v1/dashboard'))
      .resolves.toEqual({ value: 42 });

    expect(fetchMock).toHaveBeenCalledTimes(1);
    const [url, init] = fetchMock.mock.calls[0] as [string, RequestInit];
    expect(url).toBe('/api/v1/dashboard');
    expect(init.credentials).toBe('include');
    expect(new Headers(init.headers).get('Accept')).toBe('application/json');
    expect(new Headers(init.headers).has('X-CSRF-TOKEN')).toBe(false);
  });

  it('adds CSRF and idempotency headers to writes and reuses the key after a retryable failure', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse({ token: 'csrf-test-token' }))
      .mockResolvedValueOnce(jsonResponse({ error: { message: 'temporarily busy' } }, 503))
      .mockResolvedValueOnce(jsonResponse({ id: 'created-id' }, 201));

    const { api } = await import('./api');
    const request = {
      method: 'POST',
      body: JSON.stringify({ name: 'Test customer' })
    };

    await expect(api('/api/v1/customers', request))
      .rejects.toThrow('temporarily busy');
    await expect(api<{ id: string }>('/api/v1/customers', request))
      .resolves.toEqual({ id: 'created-id' });

    expect(fetchMock).toHaveBeenCalledTimes(3);
    const firstWrite = fetchMock.mock.calls[1] as [string, RequestInit];
    const retryWrite = fetchMock.mock.calls[2] as [string, RequestInit];
    const firstHeaders = new Headers(firstWrite[1].headers);
    const retryHeaders = new Headers(retryWrite[1].headers);

    expect(firstHeaders.get('X-CSRF-TOKEN')).toBe('csrf-test-token');
    expect(firstHeaders.get('Idempotency-Key')).toBeTruthy();
    expect(retryHeaders.get('Idempotency-Key')).toBe(firstHeaders.get('Idempotency-Key'));
    expect(firstWrite[1].credentials).toBe('include');
  });

  it('returns undefined for a successful 204 response', async () => {
    fetchMock
      .mockResolvedValueOnce(jsonResponse({ token: 'csrf-test-token' }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }));

    const { api } = await import('./api');
    await expect(api<void>('/api/v1/auth/logout', { method: 'POST' }))
      .resolves.toBeUndefined();
  });
});
