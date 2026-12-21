let csrfToken: string | null = null;
const pendingKeys = loadPendingKeys();

function loadPendingKeys(): Map<string, string> {
  try {
    const raw = sessionStorage.getItem('serviceflow.pending-idempotency-keys');
    if (!raw) {
      return new Map();
    }

    return new Map(JSON.parse(raw) as Array<[string, string]>);
  } catch {
    return new Map();
  }
}

function persistPendingKeys(): void {
  try {
    sessionStorage.setItem(
      'serviceflow.pending-idempotency-keys',
      JSON.stringify(Array.from(pendingKeys.entries()))
    );
  } catch {
    // Storage may be unavailable in private mode; the in-memory map still works.
  }
}

function operationKey(method: string, path: string, body: string): string {
  const signature = `${method} ${path} ${body}`;
  const existing = pendingKeys.get(signature);
  if (existing) {
    return existing;
  }

  const key = crypto.randomUUID();
  pendingKeys.set(signature, key);
  persistPendingKeys();
  return key;
}

async function csrf(): Promise<string> {
  if (csrfToken) {
    return csrfToken;
  }

  const response = await fetch('/api/v1/auth/csrf', { credentials: 'include' });
  if (!response.ok) {
    throw new Error('Unable to obtain a CSRF token.');
  }

  const payload = (await response.json()) as { token: string };
  csrfToken = payload.token;
  return csrfToken;
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const method = (init.method ?? 'GET').toUpperCase();
  const headers = new Headers(init.headers);
  headers.set('Accept', 'application/json');

  if (init.body && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  let operationSignature: string | null = null;

  if (method !== 'GET' && method !== 'HEAD') {
    headers.set('X-CSRF-TOKEN', await csrf());

    if (!path.startsWith('/api/v1/auth/') && !headers.has('Idempotency-Key')) {
      const bodyText = typeof init.body === 'string' ? init.body : '';
      operationSignature = `${method} ${path} ${bodyText}`;
      headers.set('Idempotency-Key', operationKey(method, path, bodyText));
    }
  }

  const response = await fetch(path, {
    ...init,
    headers,
    credentials: 'include'
  });

  if (!response.ok) {
    let message = `Request failed with HTTP ${response.status}.`;
    try {
      const payload = (await response.json()) as { error?: { message?: string } };
      message = payload.error?.message ?? message;
    } catch {
      // Keep the status-based message.
    }

    throw new Error(message);
  }

  const payload = response.status === 204 ? (undefined as T) : ((await response.json()) as T);

  if (operationSignature) {
    pendingKeys.delete(operationSignature);
    persistPendingKeys();
  }

  return payload;
}

export async function login(userName: string, password: string): Promise<void> {
  await api('/api/v1/auth/login', {
    method: 'POST',
    body: JSON.stringify({ userName, password, rememberMe: true })
  });
  csrfToken = null;
}

export async function logout(): Promise<void> {
  await api('/api/v1/auth/logout', { method: 'POST' });
  csrfToken = null;
}
