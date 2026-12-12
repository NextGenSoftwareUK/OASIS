# React companion production bundle experiment

Mike (GPT) produced a local Vite production bundle of OPORTAL-React `0ffcf0a7d40c39cae5c7c3cdfeae47999e916717` using the React component library source `ffa990216c41ddceb6c3a54a906da158ead575e8`. The unchanged checkout and public npm 1.2.0 still need the package fixes. The scratch source package exposed the 13 existing implementations below. It included the assets, config modules and functions.js that the package file allowlist currently omits. The scratch companion Vite build enabled JSX compilation for library .js files and installed sass-embedded 1.108.2. The library barrel resolved NavBar.jsx explicitly, and re-exported the real defaults for AvatarConnect, KarmaToast, OasisModal, ProviderDropdown and StarField.

| Companion import | Existing source under src/components |
| --- | --- |
| `SideNav` | `common/sidebar/Sidebar.jsx` |
| `Login` | `Login.js` |
| `Signup` | `Signup.js` |
| `VerifyEmail` | `VerifyEmail.js` |
| `ResetPassword` | `ResetPassword.js` |
| `ForgotPassword` | `pages/forgotPassword.js` |
| `AvatarProfile` | `popups/avatar/index.jsx` |
| `EditAvatar` | `popups/avatar/components/EditAvatar.jsx` |
| `ViewAvatar` | `popups/avatar/components/ViewAvatar.jsx` |
| `ViewAvatarKarma` | `popups/karma/components/ViewAvatarKarma.jsx` |
| `KarmaPanel` | `popups/karma/index.jsx` |
| `Confirmation` | `popups/confirmation/Confirmation.js` |
| `ComingSoon` | `popups/comingsoon/ComingSoon.jsx` |

Vite 5.4.21 transformed 1168 modules and returned exit 0. This establishes a build path using real source components. Authenticated runtime is unverified, and the library uses React Router 5 while the app uses React Router 6. No repository package, deployment, DNS or live API was changed. The disposable checkouts, package and build outputs were removed.

## Dev WEB4 sign-in follow-up

The disposable companion route rendered the existing AvatarConnect control instead of mounting the legacy Login modal without its required props. It passed the explicit VITE_OASIS_API_URL development origin. AvatarConnect used WEB4 SDK 2.2.0, checked the successful session emitted by auth.login and read Karma using session.avatarId. The repacked component library included all of src, including its real assets and configuration. Vite built 1168 modules. Hidden Edge loaded the compiled bundle on loopback with browser connections limited to dev WEB4 and submitted the form using a David-authorized spare avatar. Native login and Karma both returned HTTP 200 after HTTP 204 CORS preflights. The app stored an avatar ID and bearer in browser session storage. No credential or token was retained in the receipt. Browser and build files were removed.

This proves the corrected local build can sign in through hosted dev WEB4. The original published package and companion repositories were not updated, and the live alias checks remain open.

## Published review branches

The [component library commit](https://github.com/NextGenSoftwareUK/OASIS-React-UI-Component-Library/commit/1e053c9f16ca7faca56bcb252c53a5543111d073) supplies the real source exports, complete npm source files, correct SDK session and numeric Karma handling, and dev API configuration. The [companion app commit](https://github.com/NextGenSoftwareUK/OPORTAL-React/commit/09ae2856ac7581f0ccb4d9da61a59dfd2df0abed) pins that source archive and uses AvatarConnect on the root route. The exact dev build used VITE_OASIS_API_URL, transformed 1168 modules and authenticated in background Edge against hosted dev WEB4. Login and numeric Karma independently returned HTTP 200. Only review branches were pushed. The browser profile and disposable build were removed.
