<script lang="ts">
  import { onMount } from 'svelte';
  import { defineSigninButton } from './oasis-avatar-sso';
  export let clientId: string; export let redirectUri: string; export let apiUrl: string | undefined = undefined; export let hubUrl: string | undefined = undefined;
  export let variant: 'light' | 'dark' | 'outline' = 'light'; export let size: 'small' | 'medium' | 'large' | 'icon' = 'medium';
  export let text: 'signin' | 'signup' | 'continue' = 'signin'; export let textOnly = false;
  onMount(() => defineSigninButton());
</script>
<oasis-signin-button client-id={clientId} redirect-uri={redirectUri} api-url={apiUrl} hub-url={hubUrl} {variant} {size} {text} text-only={textOnly ? '' : undefined} on:error />
