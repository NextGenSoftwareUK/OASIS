import React, { useEffect, useRef } from 'react';
import { defineSigninButton, OasisAvatarSSO, OasisAvatarSSOOptions } from './oasis-avatar-sso';

export interface OasisSignInButtonProps extends Omit<OasisAvatarSSOOptions, 'storage' | 'fetch' | 'navigate'> {
  variant?: 'light' | 'dark' | 'outline'; size?: 'small' | 'medium' | 'large' | 'icon';
  text?: 'signin' | 'signup' | 'continue'; textOnly?: boolean; onError?: (e: unknown) => void;
}
/** Sign In With OASIS Avatar. Render it; handle the redirect back with useOasisCallback. */
export function OasisSignInButton({ clientId, redirectUri, apiUrl, hubUrl, variant = 'light', size = 'medium', text = 'signin', textOnly, onError }: OasisSignInButtonProps) {
  const ref = useRef<HTMLElement>(null);
  useEffect(() => { defineSigninButton(); const el = ref.current as any; const h = (e: CustomEvent) => onError?.(e.detail); el?.addEventListener('error', h); return () => el?.removeEventListener('error', h); }, [onError]);
  const attrs: Record<string, string> = { 'client-id': clientId, 'redirect-uri': redirectUri, variant, size, text };
  if (apiUrl) attrs['api-url'] = apiUrl; if (hubUrl) attrs['hub-url'] = hubUrl; if (textOnly) attrs['text-only'] = '';
  return React.createElement('oasis-signin-button', { ref, ...attrs });
}
/** On the redirect page: finishes sign-in and returns the session (or an error). */
export function useOasisCallback(options: OasisAvatarSSOOptions, onDone: (s: Awaited<ReturnType<OasisAvatarSSO['handleCallback']>>) => void, onError?: (e: unknown) => void) {
  useEffect(() => { const sso = new OasisAvatarSSO(options); if (sso.isCallback()) sso.handleCallback().then(onDone, onError); }, []);
}
