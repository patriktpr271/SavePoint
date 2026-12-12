/**
 * The message to show for a failed request: the server's own message for 4xx answers
 * (e.g. "The list name contains language that isn't allowed here."), otherwise the fallback.
 * Server errors (5xx) never show their message: it can be technical.
 */
export async function readErrorMessage(response: Response, fallback: string): Promise<string> {
  if (response.status < 400 || response.status >= 500) return fallback;
  try {
    const body = await response.json();
    if (body && typeof body.message === 'string' && body.message.trim()) return body.message;
  } catch {
    // Not JSON: use the fallback.
  }
  return fallback;
}
