# CelestialSpaces API

## 📋 **Table of Contents**

- [Overview](#overview)
- [CelestialSpace Management](#celestialspace-management)
- [CelestialSpace Operations](#celestialspace-operations)
- [Error Responses](#error-responses)

## Overview

The CelestialSpaces API provides space region management for the STAR ecosystem. It handles space sectors, regions, and zones.

## Persisted identity and returned relationships

The `STARCelestialSpace` wrapper persists `celestialSpaceType` and `celestialSpaceId` through the normal Holon metadata path. `celestialSpaceId` identifies the underlying space; `starnetdna.id` is the stable STARNET resource identity and `id` is the stored record/version identity. A shallow consumer can match a body’s returned `parentCelestialSpaceId` to this underlying ID without hydrating an entire child graph. Existing rows without these fields are not silently repaired.

Reads preserve actual provider errors even when the legacy test-data setting is enabled. A successful empty list means no returned records; it is not a replacement for a failed backend read. Routes and declared response fields are unchanged.

## CelestialSpace Management

### Get All CelestialSpaces
```http
GET /api/celestialspaces
Authorization: Bearer YOUR_TOKEN
```

### Get CelestialSpace by ID
```http
GET /api/celestialspaces/{celestialSpaceId}
Authorization: Bearer YOUR_TOKEN
```

### Create CelestialSpace
```http
POST /api/celestialspaces
Authorization: Bearer YOUR_TOKEN
```

### Update CelestialSpace
```http
PUT /api/celestialspaces/{celestialSpaceId}
Authorization: Bearer YOUR_TOKEN
```

### Delete CelestialSpace
```http
DELETE /api/celestialspaces/{celestialSpaceId}
Authorization: Bearer YOUR_TOKEN
```

## CelestialSpace Operations

### Explore CelestialSpace
```http
POST /api/celestialspaces/{celestialSpaceId}/explore
Authorization: Bearer YOUR_TOKEN
```

### Claim CelestialSpace
```http
POST /api/celestialspaces/{celestialSpaceId}/claim
Authorization: Bearer YOUR_TOKEN
```

## Error Responses

### CelestialSpace Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "CelestialSpace not found"
}
```

---

## Navigation

**← Previous:** [CelestialBodies API](CelestialBodies-API.md) | **Next:** [NFTs API](NFTs-API.md) →
