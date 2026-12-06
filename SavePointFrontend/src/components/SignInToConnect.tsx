import { requestSignIn } from '../lib/signInPrompt';

const SignInToConnect: React.FC<{ platform: string }> = ({ platform }) => (
  <>
    <h2 className="text-2xl font-bold [font-stretch:80%]">Sign in to connect your {platform} library</h2>
    <p className="mt-2 text-sm text-base-content/75">
      Your {platform} games show up here once you have a SavePoint account.
    </p>
    <button type="button" className="btn btn-primary mt-5" onClick={() => requestSignIn()}>
      Sign in
    </button>
  </>
);

export default SignInToConnect;
