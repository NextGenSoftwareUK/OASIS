export interface OasisAvatarSSOOptions { clientId: string; redirectUri: string; apiUrl?: string; hubUrl?: string; scope?: string; storage?: Storage; fetch?: typeof fetch; navigate?: (url: string) => void; issuer?: string; crypto?: Crypto; }
export interface AvatarSession { accessToken: string; refreshToken?: string; expiresIn?: number; avatar: Record<string, unknown>; }
export declare const DEFAULTS: { apiUrl: string; hubUrl: string; scope: string };
export declare function b64url(bytes: Uint8Array): string;
export declare function randomString(n?: number, c?: Crypto): string;
export declare function challengeFor(verifier: string, c?: Crypto): Promise<string>;
export declare class OasisAvatarSSO {
  constructor(o: OasisAvatarSSOOptions);
  signIn(extra?: Record<string, string>): Promise<void>;
  isCallback(url?: string): boolean;
  handleCallback(url?: string): Promise<AvatarSession>;
  verifyIdToken(jwt: string, nonce?: string, now?: number): Promise<Record<string, unknown>>;
  getSession(): AvatarSession | null;
  signOut(): void;
}
export declare function defineSigninButton(name?: string): void;
