# Holons API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Holon Management](#holon-management)
- [Holon Operations](#holon-operations)
- [Error Responses](#error-responses)

## Overview

The Holons API provides holon (data object) management for the STAR ecosystem. It handles holons as universal data containers.

## Holon Management

### Get All Holons
```http
GET /api/holons
Authorization: Bearer YOUR_TOKEN
```

### Get Holon by ID
```http
GET /api/holons/{holonId}
Authorization: Bearer YOUR_TOKEN
```

### Create Holon
```http
POST /api/holons
Authorization: Bearer YOUR_TOKEN
```

### Update Holon
```http
PUT /api/holons/{holonId}
Authorization: Bearer YOUR_TOKEN
```

`POST` and `PUT` on a STARNET holon (holons, and every other STARNET type: OAPPs, templates, quests and the rest) never
store the body as sent. `PUT` loads the stored record, checks you own it, and copies only the editable fields (name,
description and the like) onto it; the body's children, STARNET DNA (author, publish state, downloads, hashes),
`HolonType` and protected MetaData keys are ignored, and a holon named as a child is not written. `POST` ignores the
body's children, protected MetaData keys and DNA author, publish, download and hash fields, sets you as the author, and
refuses an existing id. Protected MetaData keys include any key that names a field you cannot change, such as `Id` or
`ParentHolonId`.

### Edit Holon
```http
POST /api/holons/{holonId}/edit
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{ "newDNA": { "name": "New name", "description": "New description" } }
```

`/edit` (on holons and every other STARNET type) changes the latest version of your item, its other versions and your
installs of it. Only the editable DNA fields are taken from `newDNA` (name, description, launch target, dependencies,
tags and non-system MetaData); each version keeps its own id, author, version, publish, download, install and hash
fields. Editing another avatar's item is refused.

### Delete Holon
```http
DELETE /api/holons/{holonId}
Authorization: Bearer YOUR_TOKEN
```

### List Holons by Type, Parent or Metadata
```http
GET /api/holons/by-type/{type}
GET /api/holons/by-parent/{parentId}
GET /api/holons/by-metadata?key={key}&value={value}
Authorization: Bearer YOUR_TOKEN
```

These lists, the matching gRPC calls (`GetHolonsByType`, `GetHolonsByParent`, `GetHolonsByMetadata`) and the other STAR
list routes built on them (celestial bodies, celestial spaces, GeoNFTs, parks and zomes) return only the holons the caller
may see: their own, holons shared with them (directly, through a group or through a parent's grant) and public holons.
Each holon is cut down to the fields the caller may read. A Wizard sees everything. A request without a signed-in avatar
sees public holons only.

## Holon Operations

### Link Holons
```http
POST /api/holons/{holonId}/link
Authorization: Bearer YOUR_TOKEN
```

### Get Holon Children
```http
GET /api/holons/{holonId}/children
Authorization: Bearer YOUR_TOKEN
```

### Get Holon Parent
```http
GET /api/holons/{holonId}/parent
Authorization: Bearer YOUR_TOKEN
```

## Error Responses

### Holon Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "Holon not found"
}
```

---

## Navigation

**← Previous:** [GeoHotSpots API](GeoHotSpots-API.md) | **Next:** [Zomes API](Zomes-API.md) →
