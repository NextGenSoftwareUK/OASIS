export interface ExternalSignInResult { status: 'signed_in' | 'signed_up' | 'linked' | 'link_required' | 'error'; message?: string; errorCode?: string; provider?: string; email?: string; avatar?: any }
export interface ExternalOptions { apiUrl?: string; fetchImpl?: typeof fetch }
export function listExternalProviders(o?: ExternalOptions): Promise<string[]>;
export function startExternalSignIn(provider: string, o: ExternalOptions & { returnUrl: string; link?: boolean; token?: string; secondFactorCode?: string; recoveryCode?: string; navigate?: (url: string) => void; storage?: Pick<Storage, 'setItem'> | null }): Promise<string>;
export function isExternalReturn(href?: string): boolean;
export function completeExternalSignIn(o?: ExternalOptions & { href?: string; history?: Pick<History, 'replaceState'> | null; token?: string; storage?: Pick<Storage, 'getItem' | 'removeItem'> | null }): Promise<ExternalSignInResult>;
