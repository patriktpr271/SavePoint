/** Lets any page ask the navbar to open its sign-in window. */
export const OPEN_LOGIN_EVENT = 'savepoint:open-login';

export function requestLogin(): void {
  window.dispatchEvent(new Event(OPEN_LOGIN_EVENT));
}
