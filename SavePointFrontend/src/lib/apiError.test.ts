import { describe, it, expect } from 'vitest';
import { readErrorMessage } from './apiError';

const json = (status: number, body: unknown) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });

describe('readErrorMessage', () => {
  it('shows the server message for a 400', async () => {
    const response = json(400, { message: "The list name contains language that isn't allowed here.", errorCode: 'LIST_NAME_NOT_ALLOWED' });
    await expect(readErrorMessage(response, 'Failed')).resolves.toBe("The list name contains language that isn't allowed here.");
  });

  it('falls back for server errors', async () => {
    await expect(readErrorMessage(json(500, { message: 'NullReferenceException at ...' }), 'Failed')).resolves.toBe('Failed');
  });

  it('falls back when the body is not JSON or has no message', async () => {
    await expect(readErrorMessage(new Response('oops', { status: 400 }), 'Failed')).resolves.toBe('Failed');
    await expect(readErrorMessage(json(400, { errorCode: 'X' }), 'Failed')).resolves.toBe('Failed');
  });
});
