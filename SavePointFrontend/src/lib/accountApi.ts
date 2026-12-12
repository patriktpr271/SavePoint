/** Calls to /api/auth/*: answers come back as { ok, data } so forms can show the server's message. */
export interface ApiResult<T = Record<string, unknown>> {
  ok: boolean;
  status: number;
  data: T & { message?: string; errors?: Record<string, string[]> };
}

export async function postJson<T = Record<string, unknown>>(path: string, body?: unknown): Promise<ApiResult<T>> {
  const response = await fetch(path, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  const data = await response.json().catch(() => ({}));
  return { ok: response.ok, status: response.status, data };
}

/** The first useful error text in an API answer (a message, or ASP.NET validation errors). */
export function errorText<T>(result: ApiResult<T>, fallback: string): string[] {
  if (result.status === 429) return ['Too many attempts. Wait a minute, then try again.'];
  if (result.data.message) return [result.data.message];
  if (result.data.errors) return Object.values(result.data.errors).flat();
  return [fallback];
}

/** Reads "uid" and "code" from a link like /confirm-email#uid=..&code=.. (the part after # never reaches the server). */
export function readLinkFragment(hash: string): { uid: string; code: string } | null {
  const params = new URLSearchParams(hash.replace(/^#/, ''));
  const uid = params.get('uid');
  const code = params.get('code');
  return uid && code ? { uid, code } : null;
}

export interface TwoFactorStatus {
  enabled: boolean;
  recoveryCodesLeft: number;
  signedInWithTwoFactor: boolean;
}

export interface AuthenticatorSetup {
  sharedKey: string;
  authenticatorUri: string;
}
