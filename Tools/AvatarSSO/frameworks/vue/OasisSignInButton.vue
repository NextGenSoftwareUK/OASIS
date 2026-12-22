<script setup lang="ts">
import { onMounted } from 'vue';
import { defineSigninButton } from './oasis-avatar-sso';
withDefaults(defineProps<{ clientId: string; redirectUri: string; apiUrl?: string; hubUrl?: string; variant?: 'light' | 'dark' | 'outline'; size?: 'small' | 'medium' | 'large' | 'icon'; text?: 'signin' | 'signup' | 'continue'; textOnly?: boolean }>(), { variant: 'light', size: 'medium', text: 'signin' });
onMounted(() => defineSigninButton());
</script>
<template>
  <oasis-signin-button :client-id="clientId" :redirect-uri="redirectUri" :api-url="apiUrl" :hub-url="hubUrl" :variant="variant" :size="size" :text="text" :text-only="textOnly ? '' : undefined" />
</template>
