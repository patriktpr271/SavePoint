/**
 * Ask the navbar to open the sign-in or sign-up dialog from anywhere in the app
 * (e.g. when a signed-out visitor clicks "Want to play").
 */
const SIGN_IN = 'savepoint:open-sign-in';
const REGISTER = 'savepoint:open-register';

export const requestSignIn = () => window.dispatchEvent(new Event(SIGN_IN));
export const requestRegister = () => window.dispatchEvent(new Event(REGISTER));

const subscribe = (name: string, handler: () => void) => {
  window.addEventListener(name, handler);
  return () => window.removeEventListener(name, handler);
};

export const onSignInRequested = (handler: () => void) => subscribe(SIGN_IN, handler);
export const onRegisterRequested = (handler: () => void) => subscribe(REGISTER, handler);
