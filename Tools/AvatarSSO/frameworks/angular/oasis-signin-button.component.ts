import { Component, CUSTOM_ELEMENTS_SCHEMA, Injectable, Input, OnInit } from '@angular/core';
import { OasisAvatarSSO, OasisAvatarSSOOptions, defineSigninButton } from './oasis-avatar-sso';

@Component({
  selector: 'oasis-signin',
  standalone: true,
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  template: `<oasis-signin-button [attr.client-id]="clientId" [attr.redirect-uri]="redirectUri" [attr.api-url]="apiUrl" [attr.hub-url]="hubUrl"
    [attr.variant]="variant" [attr.size]="size" [attr.text]="text" [attr.text-only]="textOnly ? '' : null"></oasis-signin-button>`,
})
export class OasisSignInComponent implements OnInit {
  @Input({ required: true }) clientId!: string; @Input({ required: true }) redirectUri!: string;
  @Input() apiUrl?: string; @Input() hubUrl?: string;
  @Input() variant: 'light' | 'dark' | 'outline' = 'light'; @Input() size: 'small' | 'medium' | 'large' | 'icon' = 'medium';
  @Input() text: 'signin' | 'signup' | 'continue' = 'signin'; @Input() textOnly = false;
  ngOnInit() { defineSigninButton(); }
}

/** Call completeSignIn() on the redirect route. */
@Injectable({ providedIn: 'root' })
export class OasisSsoService {
  create(options: OasisAvatarSSOOptions) { return new OasisAvatarSSO(options); }
  completeSignIn(options: OasisAvatarSSOOptions) { return this.create(options).handleCallback(); }
}
