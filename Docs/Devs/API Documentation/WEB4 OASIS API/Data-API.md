# Data API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Data Management](#data-management)
- [Data Operations](#data-operations)
- [Data Analytics](#data-analytics)
- [Data Security](#data-security)
- [Error Responses](#error-responses)

## Overview

The Data API provides comprehensive data management services for the OASIS ecosystem. It handles data storage, retrieval, processing, and analytics with support for multiple data types, real-time updates, and advanced security features.

## Data Management

### Get All Data
```http
GET /api/data
Authorization: Bearer YOUR_TOKEN
```

**Query Parameters:**
- `limit` (int, optional): Number of results (default: 50)
- `offset` (int, optional): Number to skip (default: 0)
- `type` (string, optional): Filter by type (User, System, Application, External)
- `status` (string, optional): Filter by status (Active, Inactive, Archived, Deleted)
- `category` (string, optional): Filter by category (Profile, Settings, Analytics, Logs)
- `sortBy` (string, optional): Sort field (name, createdAt, lastModified, size)
- `sortOrder` (string, optional): Sort order (asc/desc, default: desc)

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "data": [
        {
          "id": "data_123",
          "name": "User Profile Data",
          "type": "User",
          "category": "Profile",
          "status": "Active",
          "owner": {
            "id": "user_123",
            "username": "john_doe",
            "avatar": "https://example.com/avatars/john.jpg"
          },
          "size": 1024,
          "format": "JSON",
          "encryption": "AES-256",
          "metadata": {
            "description": "User profile information",
            "tags": ["profile", "user", "personal"],
            "version": "1.0",
            "schema": "UserProfile"
          },
          "permissions": {
            "read": true,
            "write": true,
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
    "message": "Data retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Data by ID
```http
GET /api/data/{dataId}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `dataId` (string): Data UUID

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "id": "data_123",
      "name": "User Profile Data",
      "type": "User",
      "category": "Profile",
      "status": "Active",
      "owner": {
        "id": "user_123",
        "username": "john_doe",
        "avatar": "https://example.com/avatars/john.jpg"
      },
      "size": 1024,
      "format": "JSON",
      "encryption": "AES-256",
      "content": {
        "firstName": "John",
        "lastName": "Doe",
        "email": "john@example.com",
        "phone": "+1234567890",
        "address": {
          "street": "123 Main St",
          "city": "New York",
          "state": "NY",
          "zipCode": "10001",
          "country": "USA"
        },
        "preferences": {
          "language": "en-US",
          "timezone": "UTC",
          "currency": "USD",
          "notifications": true
        }
      },
      "metadata": {
        "description": "User profile information",
        "tags": ["profile", "user", "personal"],
        "version": "1.0",
        "schema": "UserProfile"
      },
      "permissions": {
        "read": true,
        "write": true,
        "delete": true,
        "share": false
      },
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC"
      },
      "analytics": {
        "views": 10,
        "downloads": 5,
        "shares": 0,
        "lastAccessed": "2024-01-20T14:30:00Z"
      },
      "createdAt": "2024-01-20T14:30:00Z",
      "lastModified": "2024-01-20T14:30:00Z"
    },
    "message": "Data retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Create Data
```http
POST /api/data
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Request Body:**
```json
{
  "name": "User Settings Data",
  "type": "User",
  "category": "Settings",
  "content": {
    "theme": "dark",
    "language": "en-US",
    "timezone": "UTC",
    "currency": "USD",
    "notifications": {
      "email": true,
      "push": true,
      "sms": false
    },
    "privacy": {
      "profileVisibility": "public",
      "dataSharing": "limited",
      "analytics": true
    }
  },
  "metadata": {
    "description": "User settings and preferences",
    "tags": ["settings", "user", "preferences"],
    "version": "1.0",
    "schema": "UserSettings"
  },
  "permissions": {
    "read": true,
    "write": true,
    "delete": true,
    "share": false
  }
}
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "id": "data_124",
      "name": "User Settings Data",
      "type": "User",
      "category": "Settings",
      "status": "Active",
      "owner": {
        "id": "user_123",
        "username": "john_doe",
        "avatar": "https://example.com/avatars/john.jpg"
      },
      "size": 512,
      "format": "JSON",
      "encryption": "AES-256",
      "content": {
        "theme": "dark",
        "language": "en-US",
        "timezone": "UTC",
        "currency": "USD",
        "notifications": {
          "email": true,
          "push": true,
          "sms": false
        },
        "privacy": {
          "profileVisibility": "public",
          "dataSharing": "limited",
          "analytics": true
        }
      },
      "metadata": {
        "description": "User settings and preferences",
        "tags": ["settings", "user", "preferences"],
        "version": "1.0",
        "schema": "UserSettings"
      },
      "permissions": {
        "read": true,
        "write": true,
        "delete": true,
        "share": false
      },
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC"
      },
      "analytics": {
        "views": 0,
        "downloads": 0,
        "shares": 0,
        "lastAccessed": null
      },
      "createdAt": "2024-01-20T14:30:00Z",
      "lastModified": "2024-01-20T14:30:00Z"
    },
    "message": "Data created successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Update Data
```http
PUT /api/data/{dataId}
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `dataId` (string): Data UUID

**Request Body:**
```json
{
  "name": "Updated User Settings Data",
  "content": {
    "theme": "light",
    "language": "es-ES",
    "timezone": "Europe/Madrid",
    "currency": "EUR",
    "notifications": {
      "email": true,
      "push": false,
      "sms": false
    },
    "privacy": {
      "profileVisibility": "private",
      "dataSharing": "none",
      "analytics": false
    }
  },
  "metadata": {
    "description": "Updated user settings and preferences",
    "tags": ["settings", "user", "preferences", "updated"],
    "version": "1.1",
    "schema": "UserSettings"
  }
}
```

### Delete Data
```http
DELETE /api/data/{dataId}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `dataId` (string): Data UUID

## Data Operations

### Save Data
```http
POST /api/data/save
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Request Body:**
```json
{
  "key": "user_preferences",
  "value": {
    "theme": "dark",
    "language": "en-US",
    "timezone": "UTC",
    "currency": "USD"
  },
  "metadata": {
    "description": "User preferences",
    "tags": ["preferences", "user"],
    "version": "1.0"
  }
}
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "key": "user_preferences",
      "value": {
        "theme": "dark",
        "language": "en-US",
        "timezone": "UTC",
        "currency": "USD"
      },
      "metadata": {
        "description": "User preferences",
        "tags": ["preferences", "user"],
        "version": "1.0"
      },
      "savedAt": "2024-01-20T14:30:00Z"
    },
    "message": "Data saved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Load Data
```http
GET /api/data/load/{key}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `key` (string): Data key

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "key": "user_preferences",
      "value": {
        "theme": "dark",
        "language": "en-US",
        "timezone": "UTC",
        "currency": "USD"
      },
      "metadata": {
        "description": "User preferences",
        "tags": ["preferences", "user"],
        "version": "1.0"
      },
      "loadedAt": "2024-01-20T14:30:00Z"
    },
    "message": "Data loaded successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Delete Data
```http
DELETE /api/data/delete/{key}
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `key` (string): Data key

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "key": "user_preferences",
      "deletedAt": "2024-01-20T14:30:00Z"
    },
    "message": "Data deleted successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### List Data
```http
GET /api/data/list
Authorization: Bearer YOUR_TOKEN
```

**Query Parameters:**
- `limit` (int, optional): Number of results (default: 50)
- `offset` (int, optional): Number to skip (default: 0)
- `filter` (string, optional): Filter by key pattern
- `sortBy` (string, optional): Sort field (key, createdAt, lastModified)
- `sortOrder` (string, optional): Sort order (asc/desc, default: asc)

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "data": [
        {
          "key": "user_preferences",
          "value": {
            "theme": "dark",
            "language": "en-US",
            "timezone": "UTC",
            "currency": "USD"
          },
          "metadata": {
            "description": "User preferences",
            "tags": ["preferences", "user"],
            "version": "1.0"
          },
          "createdAt": "2024-01-20T14:30:00Z",
          "lastModified": "2024-01-20T14:30:00Z"
        },
        {
          "key": "user_settings",
          "value": {
            "notifications": true,
            "privacy": "public",
            "sharing": "limited"
          },
          "metadata": {
            "description": "User settings",
            "tags": ["settings", "user"],
            "version": "1.0"
          },
          "createdAt": "2024-01-20T14:25:00Z",
          "lastModified": "2024-01-20T14:25:00Z"
        }
      ],
      "totalCount": 2,
      "limit": 50,
      "offset": 0
    },
    "message": "Data list retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

## Data Analytics

### Get Data Statistics
```http
GET /api/data/stats
Authorization: Bearer YOUR_TOKEN
```

**Query Parameters:**
- `timeframe` (string, optional): Timeframe (hour, day, week, month)
- `type` (string, optional): Filter by data type

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "timeframe": "day",
      "statistics": {
        "data": {
          "total": 10000,
          "created": 500,
          "updated": 1000,
          "deleted": 100,
          "accessed": 2000
        },
        "byType": {
          "User": 6000,
          "System": 2000,
          "Application": 1500,
          "External": 500
        },
        "byCategory": {
          "Profile": 3000,
          "Settings": 2000,
          "Analytics": 1500,
          "Logs": 1000,
          "Other": 2500
        },
        "storage": {
          "totalSize": "10GB",
          "averageSize": "1MB",
          "largestSize": "100MB",
          "smallestSize": "1KB"
        },
        "performance": {
          "averageAccessTime": 0.1,
          "peakAccessTime": 1.0,
          "accessSuccessRate": 0.99,
          "storageEfficiency": 0.95
        }
      },
      "trends": {
        "data": "increasing",
        "storage": "increasing",
        "performance": "stable"
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Data statistics retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Data Performance
```http
GET /api/data/performance
Authorization: Bearer YOUR_TOKEN
```

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "performance": {
        "averageAccessTime": 0.1,
        "peakAccessTime": 1.0,
        "averageStorageTime": 0.05,
        "peakStorageTime": 0.5,
        "accessSuccessRate": 0.99,
        "storageSuccessRate": 0.98
      },
      "metrics": {
        "operationsPerSecond": 1000,
        "averageLatency": 0.1,
        "p95Latency": 0.5,
        "p99Latency": 1.0,
        "errorRate": 0.01,
        "successRate": 0.99
      },
      "trends": {
        "accessTime": "stable",
        "storageTime": "stable",
        "successRate": "stable",
        "errorRate": "decreasing"
      },
      "breakdown": {
        "User": {
          "averageAccessTime": 0.1,
          "averageStorageTime": 0.05,
          "successRate": 0.99
        },
        "System": {
          "averageAccessTime": 0.2,
          "averageStorageTime": 0.1,
          "successRate": 0.98
        },
        "Application": {
          "averageAccessTime": 0.15,
          "averageStorageTime": 0.08,
          "successRate": 0.97
        },
        "External": {
          "averageAccessTime": 0.3,
          "averageStorageTime": 0.15,
          "successRate": 0.95
        }
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Data performance retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Get Data Health
```http
GET /api/data/health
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
        "storage": {
          "status": "Healthy",
          "health": 0.98,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "access": {
          "status": "Healthy",
          "health": 0.95,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "encryption": {
          "status": "Healthy",
          "health": 0.97,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        "analytics": {
          "status": "Healthy",
          "health": 0.92,
          "lastCheck": "2024-01-20T14:30:00Z"
        }
      },
      "checks": [
        {
          "name": "Storage Test",
          "status": "Pass",
          "responseTime": 0.1,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Access Test",
          "status": "Pass",
          "responseTime": 0.05,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Encryption Test",
          "status": "Pass",
          "responseTime": 0.02,
          "lastCheck": "2024-01-20T14:30:00Z"
        },
        {
          "name": "Analytics Test",
          "status": "Pass",
          "responseTime": 0.08,
          "lastCheck": "2024-01-20T14:30:00Z"
        }
      ],
      "alerts": [],
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Data health retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

## Who can save and delete holons

`POST /api/data/save-holon` and `save-holons` (and the matching hosted-MCP tools) save a holon only when it is new or created by the calling avatar, and the same check covers every child and grandchild holon in the saved graph that the request's `saveChildren`, `recursive` and `maxChildDepth` settings include. A graph that includes another avatar's holon is refused with HTTP 403 (`OWNERSHIP_FORBIDDEN`) and nothing is saved. If the store cannot confirm who owns a holon, the save is refused with HTTP 503 (`OWNERSHIP_LOOKUP_FAILED`). A new holon is always recorded as created by the caller, whatever `createdByAvatarId` the body carries. Wizard avatars are exempt.

Records that WEB6 managers own (A2A agent cards, messages and tasks, channel bindings and link codes, orchestrator adapters, reasoning agents, and any holon with a `HerzId` or `HerzVoucherId` metadata key) cannot be created, changed or deleted through these endpoints; they are refused with `SYSTEM_HOLON_WRITE_DENIED`.

## Waiting for replication (HyperDrive V2 holon writes)

`POST /api/data/save-holon`, `save-holons` and `delete-holon` on HyperDrive V2 accept the existing `waitForAutoReplicationResult` flag, plus an optional `replicationTimeoutMs` (0 to 30000, default 10000). The write commits first and its result is final. When the flag is set, the API then reads that operation's outbox obligations on the authoritative provider and adds to the result's `metaData`:

| Key | Value |
|---|---|
| `ReplicationOperationId` | the write's operation id |
| `ReplicationStatus` | `notReplicated` (no replication route), `complete`, `pending` (timeout reached before every target finished), `reconciliationRequired` (a target needs operator reconciliation) or `unavailable` (status could not be read; the result carries a warning) |
| `ReplicationTargets` | JSON array of `{ TargetId, State, AttemptCount, ErrorCode }` |

The keys are absent unless the writer asked. A timeout never fails or retries the write, and only the writing avatar's obligations are reported. Which providers replicate through an outbox is published by `GET /api/data/query-cql/capabilities` (`writeConsistency`).

## Holon Audit Trail

A readable history of a holon, built from the versions OASIS already keeps every time it is saved. Any app gets the same detailed trail (PIPER uses it for its "audit record of authority"), so apps do not need to rebuild it themselves.

### Get Holon Audit Trail

`GET /api/data/holon-audit-trail/{id}?fromVersion=0&toVersion=0&limit=50&offset=0`

`POST /api/data/holon-audit-trail/{id}` (same result; optional body below)

The response also carries `seal`: the result of the opt-in tamper-evidence check (status, `brokenAtVersion`, per-version `versionStatus`, `latestSeal`). See `Docs/Devs/SEALED_HOLON_HISTORY.md`. A separate check without the trail: `GET /api/data/holon-seal/verify/{id}`.

```json
{
  "fieldLabels": { "goals": "Therapy goals" },
  "skipKeys": ["lastSeen", "updatedAt"],
  "fromVersion": 0,
  "toVersion": 0,
  "limit": 50,
  "offset": 0
}
```

Response (newest entry first):

```json
{
  "result": {
    "result": {
      "holonId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
      "latestVersion": 3,
      "total": 3,
      "limit": 50,
      "offset": 0,
      "entries": [
        {
          "version": 3,
          "timestamp": "2026-11-12T10:15:00Z",
          "avatarId": "22222222-2222-2222-2222-222222222222",
          "avatarName": "bob",
          "action": "updated",
          "changes": [
            { "field": "Therapy goals", "oldValue": null, "newValue": "added 1 (Wh blends [g3])" },
            { "field": "name", "oldValue": "Student", "newValue": "Student B" }
          ]
        }
      ]
    }
  }
}
```

- **action** is `created`, `updated`, `deleted` or `restored`.
- **changes** cover the core holon fields (name, description, parent, type, custom type, active, public) and every metadata key. Long values are clipped to about 200 characters. A metadata value that is a JSON list of objects with an `id` is summarised as added / removed / changed records instead of raw JSON.
- **avatarName** is the avatar's username, or blank when it cannot be read.
- `skipKeys` (case-insensitive) leaves bookkeeping metadata out; `fieldLabels` renames fields for display.
- Paging: `limit` (default 50, max 200) and `offset` apply to the newest-first list; `fromVersion` and `toVersion` limit the version range.

**Permissions.** Only callers who may read the holon get its trail (creator, public, or shared with them; Wizards can read any). For everyone else the endpoint returns 403, and the trail only contains the fields that caller is allowed to read, so other avatars' data is never leaked.

**Implementation.** The diff lives in Core (`HolonAuditTrail`, with unit tests) and the controller only loads the versions and applies the read permission.

### How tamper-evident is the version history?

Answer taken from the code (Mongo provider, the default store; other providers differ):

- **Versions are assigned by the server.** Every save increments `Version` (HolonManager) and records `ModifiedByAvatarId` and `ModifiedDate`. There is no endpoint to edit or delete a single old version.
- **History is append-only inside the record.** The Mongo provider archives the previous revision on every save (`OasisHolonRevisionArchive`). A save that would move the version backwards or change the holon's identity is rejected, and each archived snapshot keeps a SHA-256 checksum that is verified on every read. A corrupted or edited archive entry makes the load fail rather than silently show altered history.
- **Soft delete keeps everything.** It sets the deleted fields, adds a new version and keeps all earlier versions (and it can be restored; the trail shows `deleted` then `restored`).
- **Permanent delete removes the whole holon including its history.** `DELETE /api/data/delete-holon/{id}/false` can be called by the holon's creator or a Wizard. History is not preserved after a permanent delete, so an app that needs a lasting record should soft delete only.
- **Limits.** The checksums are not chained or signed, so someone with direct database access (or a Wizard using the provider layer) could rewrite a snapshot and its checksum. The trail is tamper-resistant against API users but not cryptographically tamper-proof. Where that matters, anchor periodic hashes on a blockchain provider.

## Holon Access Log

Records who READ a holon (the version history only records writes). Off by default and opt-in: set `OASIS.AccessLog.Enabled` to `true` in `OASIS_DNA.json` (on Railway edit the `OASIS_DNA_JSON` variable). With it off nothing is recorded, queued or written. Only ids are stored, never holon content.

### Endpoints

`GET /api/data/holon-access-log/{id}?limit=50&offset=0` - who read this holon, newest first. Only the holon's owner or a Wizard (administrator) may ask; anyone else gets 403.

`GET /api/data/access-log?avatarId={id}&limit=50&offset=0` - an avatar's own reads (default), or any avatar's for a Wizard.

Each entry: `timestamp`, `avatarId`, `avatarName` (username, blank if unreadable), `appId` (from the `X-OASIS-App-Id` header), `operation` (e.g. LoadHolon), `holonType`, `holonIds` and `totalCount`, plus `ipAddress` only when `CaptureIp` is on. When the log is off both endpoints return 404.

### DNA settings (`OASIS.AccessLog`)

| Key | Default | Meaning |
|---|---|---|
| Enabled | false | Master switch. Off = zero overhead and no writes. |
| Apps | [] | App ids to record; empty = all apps once enabled. |
| HolonTypes | [] | Holon types to record; empty = all. |
| Operations | [] | LoadHolon, LoadHolonsForParent, LoadAllHolons, LoadHolonsByMetaData, LoadHolonByMetaData, Search...; empty = all reads. |
| CaptureIp | false | Also store the caller's IP (personal data). |
| RetentionDays | 365 | Events older than this are deleted automatically (MongoDB TTL index). 0 = keep forever. |
| QueueCapacity | 10000 | In-memory queue size; when full new events are dropped and counted, a read is never blocked. |
| FlushIntervalSeconds | 5 | How often the queue is written. |
| BatchSize | 500 | Events written per batch. |
| MaxHolonIdsPerEvent | 200 | A bulk read stores ONE event with at most this many ids plus the total count. |

### Things to know

- Events are stored in the MongoDBOASIS database named in `StorageProviders.MongoDBOASIS` (collection `AccessLogEvents`, append-only). MongoDB must be configured or nothing is stored.
- Volume: every read creates an event (bulk reads one event). A busy app can add millions of rows a year; keep `RetentionDays` sensible and use `Apps`, `HolonTypes` and `Operations` to record only what you need.
- Writes are asynchronous and best effort: events still queued when the node stops, or dropped when the queue is full, are lost.
- It only covers reads served through the WEB4 Data API. Reads straight from provider storage, other WEB APIs or direct database access are NOT recorded.

## Data Security

### Get Data Security
```http
GET /api/data/{dataId}/security
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `dataId` (string): Data UUID

**Response:**
```json
{
  "result": {
    "success": true,
    "data": {
      "dataId": "data_123",
      "security": {
        "encryption": "AES-256",
        "authentication": "JWT",
        "authorization": "RBAC",
        "auditLogging": true,
        "dataMasking": true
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
        "sox": true,
        "pci": true
      },
      "audit": {
        "lastAudit": "2024-01-20T14:30:00Z",
        "auditCount": 10,
        "complianceScore": 0.98
      },
      "lastUpdated": "2024-01-20T14:30:00Z"
    },
    "message": "Data security retrieved successfully"
  },
  "isError": false,
  "message": "Success"
}
```

### Update Data Security
```http
PUT /api/data/{dataId}/security
Content-Type: application/json
Authorization: Bearer YOUR_TOKEN
```

**Parameters:**
- `dataId` (string): Data UUID

**Request Body:**
```json
{
  "encryption": "AES-256",
  "authentication": "JWT",
  "authorization": "RBAC",
  "auditLogging": true,
  "dataMasking": true
}
```

## Error Responses

### Data Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "Data not found",
  "exception": "Data with ID data_123 not found"
}
```

### Invalid Data Format
```json
{
  "result": null,
  "isError": true,
  "message": "Invalid data format",
  "exception": "Data format 'InvalidFormat' is not supported"
}
```

### Data Too Large
```json
{
  "result": null,
  "isError": true,
  "message": "Data too large",
  "exception": "Data size 100MB exceeds maximum allowed size of 50MB"
}
```

### Permission Denied
```json
{
  "result": null,
  "isError": true,
  "message": "Permission denied",
  "exception": "Insufficient permissions to access this data"
}
```

### Storage Quota Exceeded
```json
{
  "result": null,
  "isError": true,
  "message": "Storage quota exceeded",
  "exception": "Storage quota of 1GB exceeded. Current usage: 1.2GB"
}
```

---

## Navigation

**← Previous:** [Karma API](Karma-API.md) | **Next:** [Wallet API](Wallet-API.md) →

---

## Purging earlier saved versions of a deleted holon (opt-in)

Every save keeps the earlier version, and an API delete is a soft delete (a tombstone version), so a deleted record's history normally remains. The purge feature removes ALL saved versions permanently. It is OFF by default (`OASIS.VersionPurge.Enabled`); see `Docs/Devs/HOLON_VERSION_PURGE.md` for what it removes, what it cannot, and how the node, avatar and app settings combine.

`DELETE /api/data/purge-holon/{id}?allowLive=false` - purge one holon. Caller must be the holon's creator or hold a Delete grant. The holon must already be deleted unless `allowLive=true`. Refused with 409 while a legal hold is set, and with 403 for a record only OASIS itself may delete (a gift, a message, settings and the like). Result: `status` (`Purged`, `PurgedPartially`, `AlreadyPurged`, `NotFound`, `Forbidden`, `Disabled`, `OnHold`, `NotDeleted`, `Failed`), `versionsRemoved`, `purgedAtUtc`, `stores[]`, `unpurgedStores[]`, `backupNote`. Cannot be undone.

`POST /api/data/purge-holons` body `{"ids":["..."],"allowLive":false}` - batch (max 100). HTTP 200 when the batch ran; read each `results[i].status`.

`POST /api/data/holon-purge-hold/{id}` body `{"reason":"parent access request"}` and `DELETE /api/data/holon-purge-hold/{id}` - set / release a legal hold that blocks both the scheduled worker and the purge calls.

`GET /api/data/holon-purge/status/{id}` - `status` (`none`, `pending`, `purged`, `cancelled`), `hold`, `purgeAfterUtc`, `purgedAtUtc`, `versionsRemoved` (owner only).

`GET /api/data/holon-seal/verify/{id}` returns status `Purged` (to the owner) for a holon that was purged.

Per-avatar and per-app settings: `GET|POST /api/avatar/version-purge` (`{"enabled":true|false|null,"days":0..3650|null}`) and the app-owner settings call (`versionPurgeEnabled`, `versionPurgeDays`).


### Who the holon lists return

`load-all-holons`, `load-holons-for-parent` and `load-holons-by-metadata` return only the holons the signed-in caller may
see: their own holons, holons shared with them (directly, through a group or through a parent's grant) and, with
`includePublic=true`, public holons. Each holon is cut down to the fields the caller may read. A Wizard sees everything.
The same rule applies to the gRPC `DataService` list calls, the Wizard-only GraphQL `allHolons` and `holonsForParent`
queries, and the MCP tool `web4_data_load_all_holons`. Inside OASIS, a list read with no reader id is anonymous and returns
public holons only.

---

## Further endpoints (reference index)

Every route below exists on `api/data/...`; they are listed here so the reference is complete. Where a route has several path variants (extra provider / auto-replication segments) the shortest form is shown. All need a Bearer token unless the controller says otherwise.

| Method | Route | What it does |
|---|---|---|
| POST | `/api/data/complete-chunked-file` | Joins previously saved chunks into one file and returns the file's id (the manifest holon's id). Every chunk must have been saved by you. |
| POST | `/api/data/copy-holon` | Copies a holon graph between two explicitly selected storage providers. |
| GET | `/api/data/copy-holon/providers` | Lists registered storage providers for an explicit copy. |
| GET | `/api/data/current-avatar/holon-count` | Returns the number of direct holons under the signed-in avatar. |
| POST | `/api/data/delete-chunked-file` | Deletes a file. A hard delete of a chunked file also removes its chunks, but only chunks saved by the file's creator; a soft delete keeps them. Ownership and revision checks are those of delete-holon. |
| DELETE | `/api/data/delete-holon-by-providerkey/{providerKey}` | Deletes a holon identified by its provider-specific storage key. |
| GET/POST | `/api/data/load-all-holons` | Load's all holons for the given HolonType. |
| GET/POST | `/api/data/load-data` | Loads custom data with the given key from the current logged in avatar. |
| GET/POST | `/api/data/load-file` | Loads a file with the given id. You can load your own files, public files, files shared with you (directly, through a group or a parent holon) and, as a Wizard, any file. Anything else returns error code `HOLON_FILE_READ_FORBIDDEN`. |
| POST | `/api/data/load-file-chunk` | Loads chunk Index (zero-based) of a chunked file. You need read access to the file (the load-file rule), and only chunks saved by the file's creator are returned; anything else returns error code `HOLON_FILE_CHUNK_FORBIDDEN`. load-file applies the same rule when it joins a chunked file. |
| POST | `/api/data/load-file-info` | Describes a file. |
| GET/POST | `/api/data/load-holon` | Load's a holon data object for the given id. |
| GET/POST | `/api/data/load-holon-by-metadata` | Loads a single holon whose metadata contains the given key/value pair. |
| GET | `/api/data/load-holon-by-providerkey/{providerKey}` | Loads a holon by its provider-specific storage key. |
| GET/POST | `/api/data/load-holons-by-metadata` | Loads all holons whose metadata contains the given key/value pair. |
| GET/POST | `/api/data/load-holons-for-parent` | Load's all holons for the given parent and the given HolonType. |
| GET | `/api/data/load-holons-for-parent-by-providerkey/{providerKey}` | Loads all child holons for the parent identified by the given provider key. |
| GET/POST | `/api/data/save-data` | Saves custom data with a given key to the current logged in avatar. |
| GET/POST | `/api/data/save-file` | Saves a file and returns the id linked to the holon that it is stored in. |
| POST | `/api/data/save-file-chunk` | Saves one chunk of a large file and returns its id. |
| POST | `/api/data/save-holon` | Save's a holon data object. |
| POST | `/api/data/save-holon-off-chain` | Save's a holon data object (meta data) to the given off-chain provider and then links its hash to the on-chain provider. |
| POST | `/api/data/save-holons` | Saves a collection of holons in a single call. |
| GET/POST | `/api/data/search-holons` | Searches holons by a text term, optionally filtering by HolonType, parent, and metadata key/value pairs. |
