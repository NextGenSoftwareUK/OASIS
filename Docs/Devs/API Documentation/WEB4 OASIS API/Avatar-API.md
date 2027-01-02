# Avatar API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Controller Structure](#controller-structure)
- [Avatar Management](#avatar-management)
- [Avatar Operations](#avatar-operations)
- [Avatar Analytics](#avatar-analytics)
- [Avatar Security](#avatar-security)
- [Error Responses](#error-responses)

## Overview

The Avatar API provides comprehensive avatar management services for the OASIS ecosystem. It handles avatar creation, customization, management, and analytics with support for multiple avatar types, real-time updates, and advanced security features.

## Controller Structure

The avatar API surface is split across three focused controllers, all mounted on `[Route("api/avatar")]` so the public URL contract is unchanged:

| Controller | File | Responsibility |
|---|---|---|
| `AvatarAuthController` | `Controllers/AvatarAuthController.cs` | Registration, email verify, JWT auth, DID auth, token refresh/revoke, password reset |
| `AvatarProfileController` | `Controllers/AvatarProfileController.cs` | Profile CRUD, portraits, karma, XP, quests, UMA, search, get-all/get-by-* |
| `AvatarAdminController` | `Controllers/AvatarAdminController.cs` | Session management, inventory management |

The legacy `AvatarController.cs` is retained as an archive with key-management code commented out for reference.

## Avatar Management

### Get All Avatars
```http
GET /api/avatar
Authorization: Bearer YOUR_TOKEN
```

**Query Parameters:**
- `limit` (int, optional): Number of results (default: 50)
- `offset` (int, optional): Number to skip (default: 0)
- `type` (string, optional): Filter by type (Human, Animal, Robot, Fantasy)
- `status` (string, optional): Filter by status (Active, Inactive, Archived, Deleted)
- `category` (string, optional): Filter by category (Gaming, Social, Professional, Creative)
- `sortBy` (string, optional): Sort field (name, createdAt, lastModified, popularity)
- `sortOrder` (string, optional): Sort order (asc/desc, default: desc)

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "avatars": [
        {
          "id": "avatar_123",
          "name": "John's Avatar",
          "type": "Human",
          "status": "Active",
          "owner": {
            "id": "user_123",
            "username": "john_doe",
            "avatar": "https://example.com/avatars/john.jpg"
          },
          "appearance": {
            "gender": "Male",
            "age": 25,
            "height": "6'0\"",
            "weight": "180 lbs",
            "skinColor": "Light",
            "hairColor": "Brown",
            "eyeColor": "Blue",
            "bodyType": "Athletic"
          },
          "customization": {
            "clothing": {
              "top": "T-Shirt",
              "bottom": "Jeans",
              "shoes": "Sneakers",
              "accessories": ["Watch", "Ring"]
            },
            "features": {
              "facialHair": "Beard",
              "glasses": "None",
              "tattoos": ["Arm Tattoo"],
              "piercings": ["Ear Piercing"]
            }
          },
          "metadata": {
            "description": "A professional avatar for business meetings",
            "tags": ["professional", "business", "formal"],
            "version": "1.0",
            "category": "Professional"
          },
          "permissions": {
            "view": true,
            "edit": true,
            "delete": true,
            "share": false
          },
          "createdAt": "2024-01-20T14:30:00Z",
          "lastModified": "2024-01-20T14:30:00Z"
        }
      ],
      "totalCount": 1,
      "limit": 50,
      "offset": 0
    },
    "message": "Avatars retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Avatar by ID
```http
GET /api/avatar/{avatarId}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "id": "avatar_123",
      "name": "John's Avatar",
      "type": "Human",
      "status": "Active",
      "owner": {
        "id": "user_123",
        "username": "john_doe",
        "avatar": "https://example.com/avatars/john.jpg"
      },
      "appearance": {
        "gender": "Male",
        "age": 25,
        "height": "6'0\"",
        "weight": "180 lbs",
        "skinColor": "Light",
        "hairColor": "Brown",
        "eyeColor": "Blue",
        "bodyType": "Athletic"
      },
      "customization": {
        "clothing": {
          "top": "T-Shirt",
          "bottom": "Jeans",
          "shoes": "Sneakers",
          "accessories": ["Watch", "Ring"]
        },
        "features": {
          "facialHair": "Beard",
          "glasses": "None",
          "tattoos": ["Arm Tattoo"],
          "piercings": ["Ear Piercing"]
        }
      },
      "metadata": {
        "description": "A professional avatar for business meetings",
        "tags": ["professional", "business", "formal"],
        "version": "1.0",
        "category": "Professional"
      },
      "permissions": {
        "view": true,
        "edit": true,
        "delete": true,
        "share": false
      },
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC"
      },
      "analytics": {
        "views": 100,
        "likes": 25,
        "shares": 10,
        "lastViewed": "2024-01-20T14:30:00Z"
      },
      "createdAt": "2024-01-20T14:30:00Z",
      "lastModified": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Create Avatar
```http
POST /api/avatar
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Request Body:**
```json
{
  "name": "Jane's Avatar",
  "type": "Human",
  "appearance": {
    "gender": "Female",
    "age": 28,
    "height": "5'6\"",
    "weight": "140 lbs",
    "skinColor": "Medium",
    "hairColor": "Blonde",
    "eyeColor": "Green",
    "bodyType": "Average"
  },
  "customization": {
    "clothing": {
      "top": "Blouse",
      "bottom": "Skirt",
      "shoes": "Heels",
      "accessories": ["Necklace", "Earrings"]
    },
    "features": {
      "facialHair": "None",
      "glasses": "None",
      "tattoos": [],
      "piercings": ["Ear Piercing"]
    }
  },
  "metadata": {
    "description": "A creative avatar for artistic projects",
    "tags": ["creative", "artistic", "casual"],
    "version": "1.0",
    "category": "Creative"
  },
  "permissions": {
    "view": true,
    "edit": true,
    "delete": true,
    "share": true
  }
}
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "id": "avatar_124",
      "name": "Jane's Avatar",
      "type": "Human",
      "status": "Active",
      "owner": {
        "id": "user_456",
        "username": "jane_smith",
        "avatar": "https://example.com/avatars/jane.jpg"
      },
      "appearance": {
        "gender": "Female",
        "age": 28,
        "height": "5'6\"",
        "weight": "140 lbs",
        "skinColor": "Medium",
        "hairColor": "Blonde",
        "eyeColor": "Green",
        "bodyType": "Average"
      },
      "customization": {
        "clothing": {
          "top": "Blouse",
          "bottom": "Skirt",
          "shoes": "Heels",
          "accessories": ["Necklace", "Earrings"]
        },
        "features": {
          "facialHair": "None",
          "glasses": "None",
          "tattoos": [],
          "piercings": ["Ear Piercing"]
        }
      },
      "metadata": {
        "description": "A creative avatar for artistic projects",
        "tags": ["creative", "artistic", "casual"],
        "version": "1.0",
        "category": "Creative"
      },
      "permissions": {
        "view": true,
        "edit": true,
        "delete": true,
        "share": true
      },
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC"
      },
      "analytics": {
        "views": 0,
        "likes": 0,
        "shares": 0,
        "lastViewed": null
      },
      "createdAt": "2024-01-20T14:30:00Z",
      "lastModified": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar created successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Update Avatar
```http
PUT /api/avatar/{avatarId}
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Request Body:**
```json
{
  "name": "Updated Jane's Avatar",
  "appearance": {
    "gender": "Female",
    "age": 29,
    "height": "5'6\"",
    "weight": "135 lbs",
    "skinColor": "Medium",
    "hairColor": "Blonde",
    "eyeColor": "Green",
    "bodyType": "Athletic"
  },
  "customization": {
    "clothing": {
      "top": "T-Shirt",
      "bottom": "Jeans",
      "shoes": "Sneakers",
      "accessories": ["Watch", "Bracelet"]
    },
    "features": {
      "facialHair": "None",
      "glasses": "Sunglasses",
      "tattoos": ["Ankle Tattoo"],
      "piercings": ["Ear Piercing", "Nose Piercing"]
    }
  },
  "metadata": {
    "description": "Updated creative avatar for artistic projects",
    "tags": ["creative", "artistic", "casual", "updated"],
    "version": "1.1",
    "category": "Creative"
  }
}
```

### Delete Avatar
```http
DELETE /api/avatar/{avatarId}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

### Avatar types at registration

`POST /api/avatar/register` (and the gRPC `Register` and MCP `web4_avatar_register` calls) creates a `User` avatar for anyone. Only an authenticated Wizard can register a `Wizard` avatar: send the Wizard's bearer token with `"avatarType": "Wizard"`. The GraphQL `register` mutation always creates a `User` avatar. The Wizard role is read from storage, never taken from the request. No API can register a `System` avatar; the OASIS creates its own system account at boot. A refused type returns error code `AVATAR_REGISTRATION_TYPE_FORBIDDEN` and nothing is saved.

### Registering without a verification email (development test accounts only)

`POST /api/avatar/register` accepts `"suppressVerificationEmail": true`. It is honoured only in these cases; everywhere else it is silently ignored, so the verification email is sent and no token is returned:

- A **Wizard** caller: always honoured (unchanged).
- Any other caller, only when **all three** hold:
  1. the operator switched it on with `OASIS_ALLOW_PROGRAMMATIC_VERIFICATION=true` (or `OASIS:AllowProgrammaticVerification=true`);
  2. the server is **positively identified as a development server**: `OASIS_ENVIRONMENT` is `development` or `dev`, or `ASPNETCORE_ENVIRONMENT` is `Development`, or Railway's `RAILWAY_ENVIRONMENT_NAME` is `development` or `dev`. `OASIS_ENVIRONMENT` or `RAILWAY_ENVIRONMENT_NAME` set to `production`, `prod` or `live` always wins and means live. With no such signal the server counts as live (fail closed);
  3. the registering email's domain ends in **`.invalid`** (the reserved TLD that can never receive mail), for example `staff1@piper.invalid`. Look-alikes such as `a@b.invalid.com`, `a.invalid@b.com` and address lists are refused.

The gRPC `Register` call follows the same rule, including the Wizard case, and reads the same operator switch. Server-internal sandbox registrations are unaffected.

**What you get back.** The register response carries the new avatar's `verificationToken` only when the caller may verify it without the emailed link: a **Wizard** caller, or a request whose `suppressVerificationEmail` was honoured as above. It is the avatar's own `verificationToken` property, at `result.result.verificationToken` (the same property every avatar has; the API hides it, together with the password hash, refresh tokens and wallet private keys, from every avatar it returns except this one case):

```json
{
  "result": {
    "isError": false,
    "isSaved": true,
    "message": "Avatar Created Successfully. No verification email was sent, so the verificationToken is returned here - POST it to /api/avatar/verify-email to activate the avatar before logging in.",
    "result": {
      "id": "6f1c2a4e-0000-0000-0000-000000000000",
      "username": "piper_test_slp_01",
      "email": "slp01@piper.invalid",
      "verificationToken": "C0FFEE..."
    }
  }
}
```

(Avatar fields shortened.) In every other case the key is left out: the avatar verifies through the emailed link. If the server could not send that email, the response `message` says so (and still carries no token). The token is never written in any other avatar response (load, search, update, authenticate and the rest). In gRPC, `Register` returns an `AvatarResponse` like every other avatar call; the token is the avatar's own `verification_token` field (field 13 of `AvatarMessage`), which follows the same rule and is empty in every other response. Complete verification with `GET /api/avatar/verify-email?token=...` (or `POST /api/avatar/verify-email` with `{ "token": "..." }`); the avatar can then authenticate as normal.

**GraphQL.** The `register` mutation follows the same rule: the `verificationToken` field of the returned `Avatar` is set only when the caller is a Wizard (GraphQL has no `suppressVerificationEmail` option, so that is never a reason). The `Avatar` type has no `password`, `resetToken` or `refreshTokens` field. The `Avatar` type lists its fields explicitly (profile, DID, HerzID, wallets without keys, the issued tokens, `mfaRequired` and `mfaChallengeToken`); holon internals, provider keys, metadata and voiceprint ids are not fields.

**GraphQL account operations.** `register`, `authenticate`, `authenticateMfa`, `verifyEmail`, `forgotPassword` and `resetPassword` need no token, and one HTTP request carries at most one of them: a second one in the same request (an alias or another field) is refused with error code `ACCOUNT_OPERATION_LIMIT`, so each costs one request against the per-IP rate limit, as on REST. Request batching is off, and requests are limited to a selection depth of 16 (introspection excepted), 512 fields, 20000 syntax nodes and 40000 tokens, with cost limits of 1000. Sign-in on REST, GraphQL and gRPC records the client address that the edge proxy reported.

**Worked example: creating many test accounts (PIPER does this).** PIPER creates test staff accounts for each role so its admin screens can be tested without mailboxes. On the dev server:

```http
POST /api/avatar/register
Content-Type: application/json

{
  "username": "piper_test_slp_01",
  "email": "slp01@piper.invalid",
  "password": "a-long-test-password",
  "firstName": "Test", "lastName": "Clinician", "title": "Ms",
  "suppressVerificationEmail": true
}
```

The response `result.result.verificationToken` is the token. Then:

```http
GET /api/avatar/verify-email?token=THE_TOKEN
```

Repeat with `slp02@piper.invalid`, `slp03@piper.invalid`, and so on. Use a domain you control under `.invalid` (for example `yourapp.invalid`); it is reserved, so it can never receive real mail. On a live server, or with a normal address, the same request still creates the avatar but sends the real verification email and returns no token.

## Avatar Operations

### Customize Avatar
```http
POST /api/avatar/{avatarId}/customize
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Request Body:**
```json
{
  "clothing": {
    "top": "Dress Shirt",
    "bottom": "Dress Pants",
    "shoes": "Dress Shoes",
    "accessories": ["Tie", "Watch"]
  },
  "features": {
    "facialHair": "Mustache",
    "glasses": "Reading Glasses",
    "tattoos": [],
    "piercings": []
  }
}
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "avatarId": "avatar_123",
      "customization": {
        "clothing": {
          "top": "Dress Shirt",
          "bottom": "Dress Pants",
          "shoes": "Dress Shoes",
          "accessories": ["Tie", "Watch"]
        },
        "features": {
          "facialHair": "Mustache",
          "glasses": "Reading Glasses",
          "tattoos": [],
          "piercings": []
        }
      },
      "customizedAt": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar customized successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Change Avatar Appearance
```http
POST /api/avatar/{avatarId}/appearance
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Request Body:**
```json
{
  "gender": "Male",
  "age": 26,
  "height": "6'1\"",
  "weight": "185 lbs",
  "skinColor": "Tan",
  "hairColor": "Black",
  "eyeColor": "Brown",
  "bodyType": "Muscular"
}
```

### Get Avatar Outfits
```http
GET /api/avatar/{avatarId}/outfits
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "avatarId": "avatar_123",
      "outfits": [
        {
          "id": "outfit_123",
          "name": "Business Casual",
          "clothing": {
            "top": "Polo Shirt",
            "bottom": "Khaki Pants",
            "shoes": "Loafers",
            "accessories": ["Watch"]
          },
          "category": "Professional",
          "createdAt": "2024-01-20T14:30:00Z"
        },
        {
          "id": "outfit_124",
          "name": "Casual Friday",
          "clothing": {
            "top": "T-Shirt",
            "bottom": "Jeans",
            "shoes": "Sneakers",
            "accessories": ["Baseball Cap"]
          },
          "category": "Casual",
          "createdAt": "2024-01-20T14:25:00Z"
        }
      ],
      "totalCount": 2
    },
    "message": "Avatar outfits retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Save Avatar Outfit
```http
POST /api/avatar/{avatarId}/outfits
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Request Body:**
```json
{
  "name": "Formal Evening",
  "clothing": {
    "top": "Tuxedo",
    "bottom": "Tuxedo Pants",
    "shoes": "Dress Shoes",
    "accessories": ["Bow Tie", "Cufflinks"]
  },
  "category": "Formal"
}
```

### Get Avatar History
```http
GET /api/avatar/{avatarId}/history
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Query Parameters:**
- `limit` (int, optional): Number of results (default: 50)
- `offset` (int, optional): Number to skip (default: 0)
- `type` (string, optional): Filter by type (Created, Updated, Customized, Outfit)
- `startDate` (string, optional): Start date (ISO 8601)
- `endDate` (string, optional): End date (ISO 8601)

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "avatarId": "avatar_123",
      "history": [
        {
          "id": "event_123",
          "type": "Created",
          "description": "Avatar created",
          "changes": {
            "name": "John's Avatar",
            "type": "Human"
          },
          "createdAt": "2024-01-20T14:30:00Z"
        },
        {
          "id": "event_124",
          "type": "Customized",
          "description": "Avatar customized",
          "changes": {
            "clothing": {
              "top": "T-Shirt",
              "bottom": "Jeans"
            }
          },
          "createdAt": "2024-01-20T14:25:00Z"
        }
      ],
      "totalCount": 2,
      "limit": 50,
      "offset": 0
    },
    "message": "Avatar history retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

## Avatar Analytics

### Get Avatar Statistics
```http
GET /api/avatar/stats
Authorization: Bearer YOUR_TOKEN
```

**Query Parameters:**
- `timeframe` (string, optional): Timeframe (hour, day, week, month)
- `type` (string, optional): Filter by avatar type

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "timeframe": "day",
      "statistics": {
        "avatars": {
          "total": 10000,
          "created": 500,
          "updated": 1000,
          "deleted": 50,
          "active": 9500
        },
        "byType": {
          "Human": 6000,
          "Animal": 2000,
          "Robot": 1500,
          "Fantasy": 500
        },
        "byCategory": {
          "Gaming": 4000,
          "Social": 3000,
          "Professional": 2000,
          "Creative": 1000
        },
        "customization": {
          "totalOutfits": 50000,
          "averageOutfitsPerAvatar": 5,
          "mostPopularOutfit": "Casual",
          "customizationRate": 0.85
        },
        "performance": {
          "averageCreationTime": 5.0,
          "averageCustomizationTime": 2.0,
          "userSatisfaction": 0.88,
          "retentionRate": 0.90
        }
      },
      "trends": {
        "avatars": "increasing",
        "customization": "increasing",
        "performance": "stable"
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar statistics retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Avatar Performance
```http
GET /api/avatar/performance
Authorization: Bearer YOUR_TOKEN
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "performance": {
        "averageCreationTime": 5.0,
        "peakCreationTime": 15.0,
        "averageCustomizationTime": 2.0,
        "peakCustomizationTime": 8.0,
        "userSatisfaction": 0.88,
        "retentionRate": 0.90
      },
      "metrics": {
        "avatarsPerHour": 50,
        "averageLatency": 2.0,
        "p95Latency": 5.0,
        "p99Latency": 10.0,
        "errorRate": 0.02,
        "successRate": 0.98
      },
      "trends": {
        "creationTime": "stable",
        "customizationTime": "stable",
        "satisfaction": "increasing",
        "retention": "stable"
      },
      "breakdown": {
        "Human": {
          "averageCreationTime": 5.0,
          "averageCustomizationTime": 2.0,
          "satisfaction": 0.90
        },
        "Animal": {
          "averageCreationTime": 4.0,
          "averageCustomizationTime": 1.5,
          "satisfaction": 0.85
        },
        "Robot": {
          "averageCreationTime": 6.0,
          "averageCustomizationTime": 3.0,
          "satisfaction": 0.88
        },
        "Fantasy": {
          "averageCreationTime": 8.0,
          "averageCustomizationTime": 4.0,
          "satisfaction": 0.92
        }
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar performance retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Avatar Health
```http
GET /api/avatar/health
Authorization: Bearer YOUR_TOKEN
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "status": "Healthy",
      "overallHealth": 0.95,
      "components": {
        "creation": {
          "status": "Healthy",
          "health": 0.98,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "customization": {
          "status": "Healthy",
          "health": 0.95,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "storage": {
          "status": "Healthy",
          "health": 0.92,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "analytics": {
          "status": "Healthy",
          "health": 0.97,
          "lastCheck": "2024-01-20T14:30:00Z"
        }
      },
      "checks": [
        {
          "name": "Creation Test",
          "status": "Pass",
          "responseTime": 5.0,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Customization Test",
          "status": "Pass",
          "responseTime": 2.0,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Storage Test",
          "status": "Pass",
          "responseTime": 1.0,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Analytics Test",
          "status": "Pass",
          "responseTime": 0.5,
          "lastCheck": "2024-01-20T14:30:00Z"
        }
      ],
      "alerts": [],
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar health retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

## Avatar Security

### Get Avatar Security
```http
GET /api/avatar/{avatarId}/security
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "avatarId": "avatar_123",
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC",
        "privacy": "Private",
        "backup": true
      },
      "access": {
        "lastAccessed": "2024-01-20T14:30:00Z",
        "accessCount": 100,
        "failedAttempts": 2,
        "locked": false
      },
      "compliance": {
        "gdpr": true,
        "ccpa": true,
        "coppa": true,
        "privacy": true
      },
      "audit": {
        "lastAudit": "2024-01-20T14:30:00Z",
        "auditCount": 5,
        "complianceScore": 0.98
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Avatar security retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Update Avatar Security
```http
PUT /api/avatar/{avatarId}/security
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `avatarId` (string): Avatar UUID

**Request Body:**
```json
{
  "encryption": "AES-256",
  "authentication": "JWT",
  "authorization": "RBAC",
  "privacy": "Private",
  "backup": true
}
```

## Error Responses

### Avatar Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "Avatar not found",
  "exception": "Avatar with ID avatar_123 not found"
}
```

### Invalid Avatar Type
```json
{
  "result": null,
  "isError": true,
  "message": "Invalid avatar type",
  "exception": "Avatar type 'InvalidType' is not supported"
}
```

### Customization Failed
```json
{
  "result": null,
  "isError": true,
  "message": "Customization failed",
  "exception": "Failed to customize avatar appearance"
}
```

### Outfit Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "Outfit not found",
  "exception": "Outfit with ID outfit_123 not found"
}
```

### Permission Denied
```json
{
  "result": null,
  "isError": true,
  "message": "Permission denied",
  "exception": "Insufficient permissions to perform this action"
}
```

---

## Multi-factor authentication (MFA)

An optional second sign-in step using an authenticator app (TOTP, 6-digit codes) with one-time recovery codes. Off by default. Set `OASIS.Security.Mfa.Enabled` to `true` in `OASIS_DNA.json` (on Railway edit `OASIS_DNA_JSON`); even then only avatars that enrol are asked for a code, so existing sign-ins keep working unchanged.

### Sign-in flow

1. `POST /api/avatar/authenticate` (password) - for an avatar WITHOUT MFA nothing changes. For an avatar with MFA the reply has no `jwtToken` or `refreshToken`; instead `result.metaData` holds `mfaRequired: true` and a single-use `mfaChallengeToken` (valid 5 minutes by default).
2. `POST /api/avatar/authenticate-mfa` with `{ "challengeToken": "...", "code": "123456" }` (or `"recoveryCode": "ABCDE-FGHIJ"`). On success the reply is the normal signed-in avatar with the JWT and refresh token.

Over GraphQL the same two steps are the `authenticate` mutation (an avatar with MFA comes back with `mfaRequired: true` and `mfaChallengeToken`, without tokens) and then `authenticateMfa(challengeToken: "...", code: "123456")` (or `recoveryCode`), which returns the signed-in avatar with `jwtToken` and `refreshToken`.

The same second step applies to `authenticate-did`. It is enforced in OASIS Core's sign-in (`AvatarManager`), before any token is issued, so no host that signs avatars in (WEB4, WEB5 STAR, WEB6, the STAR CLI) can issue tokens without it. If MFA is on in the DNA but the MFA store cannot be checked, the sign-in is refused rather than let through without the step. Hosts that cannot ask for the code refuse an MFA avatar with an error instead: gRPC `Authenticate` and STAR beam-in (the STAR CLI). The hosted MCP has no sign-in tool, and the `oasis-mcp` proxy cannot answer a second step, so an avatar with MFA uses `OASIS_BEARER_TOKEN` there. `refresh-token` and `authenticate-token` still work from a session that already passed MFA. Resetting a password does NOT remove MFA.

### Management endpoints (signed in)

| Endpoint | What it does |
|---|---|
| GET /api/avatar/mfa/status | Is MFA on, recovery codes left. |
| POST /api/avatar/mfa/enrol | Returns the secret and `otpauth://` link for the authenticator app. Not on yet. |
| POST /api/avatar/mfa/confirm `{code}` | Turns MFA on with the first code and returns the 10 recovery codes (shown once). |
| POST /api/avatar/mfa/disable `{code or recoveryCode}` | Turns MFA off. Avatar types in `AvatarTypesThatCannotDisable` must ask an administrator. |
| POST /api/avatar/mfa/recovery-codes `{code}` | Replaces the recovery codes. |
| POST /api/avatar/mfa/reset/{avatarId} | Wizard only: removes an avatar's MFA (lost device). Audited with the administrator's id. |
| GET /api/avatar/mfa/events | Enrol, verify, failure, recovery and reset events (own; a Wizard may pass `avatarId`). |

### DNA settings (`OASIS.Security.Mfa`)

| Key | Default | Meaning |
|---|---|---|
| Enabled | false | Master switch. Off = no sign-in path asks for a second step and the store is never touched. |
| Issuer | OASIS | Name shown in the authenticator app. |
| AvatarTypesThatCannotDisable | [] | e.g. ["Wizard"]: these must use an administrator reset. |
| Apps | [] | App ids whose sign-ins ask for the second step; empty = all. When set, only a sign-in from a listed app that proves its identity (`X-OASIS-App-Id` with its matching `X-OASIS-App-Key`) is scoped to those apps; a request with no verified app, or a header alone, always gets the second step, so a client cannot skip it by leaving out or changing the header. |
| CodeDigits / TimeStepSeconds / AllowedDriftSteps | 6 / 30 / 1 | TOTP parameters. |
| ChallengeTtlSeconds | 300 | How long a sign-in challenge lasts. |
| MaxChallengeAttempts | 5 | Wrong codes before a challenge is destroyed. |
| MaxFailedCodes / CooldownSeconds / MaxCooldownSeconds | 5 / 60 / 3600 | Per-avatar cool-down after repeated wrong codes; doubles up to the maximum. |
| RecoveryCodeCount | 10 | Recovery codes issued. |
| EventRetentionDays | 730 | How long the audit events are kept (0 = forever). |

### Security notes

- State lives in the MongoDBOASIS database named in the DNA (collections `AvatarMfa`, `AvatarMfaChallenges`, `AvatarMfaEvents`), not on the avatar, so API users cannot read or edit it. The TOTP secret is AES-GCM encrypted with a key derived from `Security.SecretKey`; recovery codes are stored as hashes; codes, secrets and challenge tokens are never logged.
- Setting up an authenticator needs `Security.SecretKey` in the DNA: without it `mfa/enrol` returns 400 and nothing is stored. Changing the key later makes the stored secrets unreadable, so those avatars then need an administrator reset.
- A code cannot be reused (replay protection), a challenge is single use, and wrong codes trigger a per-challenge limit and a per-avatar cool-down. The store claims each code and recovery code once, so two sign-ins sent at the same time cannot both use it, and every wrong code counts toward the cool-down.
- Not covered: someone with direct database access plus the DNA secret key could read secrets; a lost device and lost recovery codes need an administrator reset. Disabling currently needs a signed-in session plus a code (no extra password prompt).

## Credentials in avatar responses, and refresh tokens

Every avatar the API writes as JSON (REST, the gRPC and GraphQL replays, and the MCP tools) follows one contract, whoever
reads it, the avatar themselves and Wizards included:

- never the password hash, the reset or verification token, or the stored refresh credentials (`refreshTokens`);
- never a wallet private key or recovery phrase, encrypted or not. Avatar reads list wallets with their public keys and
  addresses only; the owner gets their own keys only from the wallet key routes (see Wallet-API);
- the `jwtToken` and `refreshToken` only on the response of the call that issued them: `authenticate`,
  `authenticate-mfa`, `authenticate-did` and `refresh-token`. Get-by-id, get-all-avatars and every other read leave them
  out.

Refresh tokens are stored only as a one-way hash (SHA-256, stored with the prefix `h1-`). The client keeps the token it was
given, in the `refreshToken` cookie or from the sign-in response, and sends it to `refresh-token` or `revoke-token`; OASIS
hashes it to find the session. Each refresh revokes the token it used and issues a new one (rotation on use). gRPC
`Authenticate` returns the same refresh token as REST.

After an upgrade from a version that stored refresh tokens in plain text, those stored tokens no longer match: each user
signs in again once their current JWT expires.

## Password reset

Three public routes (no session or API key needed), on `AvatarAuthController`. gRPC (`RestAvatarAuthService`), GraphQL (`forgotPassword(email, returnUrl)`, `resetPassword(token, newPassword, oldPassword)` with `returnUrl` and `oldPassword` optional) and the MCP tools (`web4_avatar_forgot_password`, `web4_avatar_validate_reset_token`, `web4_avatar_reset_password`) behave the same way, because the rules live in `AvatarManager`.

| Route | Body | Reply |
|---|---|---|
| POST /api/avatar/forgot-password | `{"email": "...", "returnUrl": "https://oportal.oasisomniverse.one/reset-password.html"}` (`returnUrl` optional) | Always `If an avatar is registered with that email address, password reset instructions have been sent to it.` |
| POST /api/avatar/validate-reset-token | `{"token": "..."}` | `Valid token`, or an error with the fixed message `The password reset token is invalid or has expired.` |
| POST /api/avatar/reset-password | `{"token": "...", "newPassword": "...", "confirmNewPassword": "..."}` | `Password reset successful, you can now login`, or an error |

- **Same reply for every email.** Forgot-password answers before it looks the account up, so the reply and its timing do not show whether the account exists. The lookup, token save and email run afterwards; their failures (and provider names) are logged on the server only.
- **Return address.** `returnUrl` must be an exact page from the DNA setting `Email.PasswordResetReturnHosts` (https, host and path; no user info, port, query or fragment; the path written exactly as listed, with no `.` or `..` segments, percent-escapes or empty segments). Anything else is refused with an error. The emailed link is that page plus `?token=<token>`.
- **Default page.** Without `returnUrl` the link goes to `/reset-password.html` on the site in `Email.OASISWebSiteURL` (scheme and host only; the live portal when the setting or the whole Email section is missing). That site must be plain https with no port or user info; otherwise no email is sent, the server logs the configuration error, and the reply is unchanged.
- **Load.** One client address may make 5 forgot-password requests a minute on the REST route; more get HTTP 429. Each server works on at most 32 forgot-password requests at once, and one email address takes one place between them however often it is requested. A request beyond the 32 is dropped (and counted), logged without the email address, and gets the same reply. A request holds its place for at most 2 minutes, and a server that is stopping waits up to 20 seconds for the requests in progress, so a redeploy does not lose emails that were already answered as sent. In HyperDrive Legacy mode the work runs on the storage provider of the request (the current provider when the request names none); in V2 it follows HyperDrive's own routing for both issuing and redeeming the token.
- **Token.** Only the SHA-256 hash of the token is stored; the token itself is only in the email. It works once, for 1 hour. A new request within 2 minutes of the last one sends nothing new (worked out from the token's own expiry, read as UTC); a later request replaces the token. Any password or email change on the avatar cancels a pending token. The token hash and its expiry are server-only: no update or save route (REST update, GraphQL `updateAvatar`, the MCP update and save tools, or an avatar rebuilt from a reply) can set, replace or clear them directly, and replies and search results never carry them. The session cutoff the server writes into the avatar's metadata (`oasis_session_revoked_before_utc`) is protected the same way.
- **Reset.** The token is the proof of ownership: `oldPassword` is not checked (it is ignored if sent). `newPassword` must be at least 6 characters on every surface. A successful reset ends every earlier session.

## Concurrent changes to an account

GraphQL `updateAvatar` needs a signed-in avatar and changes only its own title, first name and last name (a Wizard may change any
avatar's). It does not change the email address or username.

A profile update (`update-by-id`, `update-by-email`, `update-by-username`, GraphQL `updateAvatar`, `update-settings`) is applied to a fresh copy of the account, so it cannot undo a newer password, session, key or setting change made by another request. On Mongo, SQLite and Neo4j a save made from an older revision is refused; the server then loads the account again and re-applies the change, up to 3 times. If the account keeps changing, the reply is an error with code `AVATAR_SAVE_CONFLICT` ("The account was changed by another request. Load it again and retry."); the caller retries. Other storage providers do not compare revisions, so there the last writer wins.

## Data history settings (sealed history and version purge)

Both are opt-in, off by default, and apply to the signed-in avatar's own data.

`GET /api/avatar/holon-seal` / `POST /api/avatar/holon-seal` body `{"enabled":true}` - seal every version of my data (tamper-evident history). Returns `{enabled, nodeAvailable}`; `nodeAvailable` false means the server has not switched sealing on, so the choice is stored but nothing is sealed. See `Docs/Devs/SEALED_HOLON_HISTORY.md`.

`GET /api/avatar/version-purge` / `POST /api/avatar/version-purge` body `{"enabled":true|false|null,"days":0..3650|null}` - purge all earlier saved versions of my deleted data after the waiting period. `enabled` true = purge, false = never, null = follow the app and server default. `days` null = follow the app, then the server (default 30); 0 purges at deletion. Anything outside 0 to 3650 is refused with 400 and nothing is saved. Returns `{enabled, days, nodeAvailable, effectiveDays, effectiveDaysSource, globalDays}`. See `Docs/Devs/HOLON_VERSION_PURGE.md`.

## Navigation

**← Previous:** [ONET API](ONET-API.md) | **Next:** [Missions API](../WEB5%20STAR%20API/Missions-API.md) →

## Adding an item to the inventory

`POST /api/avatar/inventory`

Plain items: send the item's fields (name, description, gameSource, itemType, quantity and so on). `nftId`, `geoNFTId`, `rarity`
and a value are refused (`INVENTORY_CLIENT_FIELD_REFUSED`), and `quantity` must be 0 to 1000. NFT-backed items come through GeoNFT
collection.

Catalogue items: add `?catalogueItemId={guid}` to grant a STARNET inventory catalogue item. The server takes every field from
the catalogue; the body carries only `quantity` (0 to 1000) and `stack`.

| Error code | Meaning |
|---|---|
| `INVENTORY_CATALOGUE_FIELDS_REFUSED` | the body carried a field other than quantity or stack |
| `INVENTORY_CATALOGUE_ITEM_NOT_FOUND` | no such catalogue item |
| `INVENTORY_CATALOGUE_ITEM_NFT_BACKED` | the catalogue item is NFT-backed |

The hosted-sync `star.inventory-item.v1` command accepts the same optional `catalogueItemId`, with the same rules.

## Shared game profiles and clans

All three operations require a signed-in avatar. Keep results scoped to the current session.

| WEB4 request | JavaScript module method | Use |
| --- | --- | --- |
| GET `/api/avatar/player-card/{username}` | `avatar.playerCardByUsername({ username })` | Open another player's card. Supply a username, never an email. Show only fields returned for this viewer. Treat a missing or private card alike. |
| POST `/api/avatar/progression/sync` | `avatar.syncGameProgression()` | Refresh the signed-in avatar's portable progression. Send no body. Use the returned spells, specialisations and equipment for display. Check ownership separately before using an item. |
| GET `/api/Clan/my-roster` | `clan.myRoster()` | Read `members` from the player's clans. While `next` is present, call `clan.myRoster({ after: next })` for the next page. |

Check the avatar result's error flag before replacing a cached profile. On a roster service error, keep the last successful list for that session and offer a retry.
