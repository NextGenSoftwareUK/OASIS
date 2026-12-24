# OLand API

## 📋 **Table of Contents**

- [Overview](#overview)
- [OLand Management](#oland-management)
- [OLand Operations](#oland-operations)
- [OLand Marketplace](#oland-marketplace)
- [Error Responses](#error-responses)

## Overview

The OLand API provides virtual land management for the OASIS ecosystem. It handles land creation, ownership, trading, and development.

## OLand Management

### Get All OLand
```http
GET /api/oland
Authorization: Bearer YOUR_TOKEN
```

### Get OLand by ID
```http
GET /api/oland/{olandId}
Authorization: Bearer YOUR_TOKEN
```

### Create, update and delete OLand (Wizard only)

OLAND parcels are platform catalogue records, so these three routes need a Wizard avatar on every surface (REST, GraphQL, gRPC and the MCP tools `web4_oland_save`, `web4_oland_update` and `web4_oland_delete`). The authenticated Wizard is always the acting avatar; an avatar id in the request is ignored.

```http
POST /api/oland/save-oland
Authorization: Bearer WIZARD_TOKEN
Content-Type: application/json

{ "price": 100, "discount": 0, "topSize": 1, "rightSize": 1, "unitOfMeasure": "m", "olandsCount": 1 }
```

The body is an `Oland` object. Each save creates a new OLAND record with a new id.

```http
POST /api/oland/update-oland
Authorization: Bearer WIZARD_TOKEN
Content-Type: application/json

{ "id": "EXISTING_OLAND_ID", "price": 120, "discount": 0, "topSize": 1, "rightSize": 1, "unitOfMeasure": "m", "olandsCount": 1 }
```

An update writes a new OLAND version with a new id and `previousId` set to the id you sent.

```http
POST /api/oland/delete-oland/{olandId}
Authorization: Bearer WIZARD_TOKEN
```

Update and delete need an existing OLAND record: a missing id, or an id that is not an OLAND, returns `RecordNotFound`. Below these routes, the OLAND manager lets only the avatar that created the record, or an avatar whose stored role is Wizard, change it; anyone else gets `OWNERSHIP_FORBIDDEN`.

## OLand Operations

### Purchase OLand
```http
POST /api/oland/{olandId}/purchase
Authorization: Bearer YOUR_TOKEN
```

Card orders are released when their quote or checkout expires; native-payment orders are released two hours after expiry unless the payment was verified. A refunded card payment or a lost chargeback moves the order to `refunded`, an opened dispute to `disputed`; the parcels stay held for review and no mint happens.

### Transfer OLand
```http
POST /api/oland/{olandId}/transfer
Authorization: Bearer YOUR_TOKEN
```

### Develop OLand
```http
POST /api/oland/{olandId}/develop
Authorization: Bearer YOUR_TOKEN
```

### Get OLand Ownership
```http
GET /api/oland/{olandId}/ownership
Authorization: Bearer YOUR_TOKEN
```

## OLand Marketplace

### List OLand for Sale
```http
POST /api/oland/{olandId}/list
Authorization: Bearer YOUR_TOKEN
```

### Get OLand Listings
```http
GET /api/oland/marketplace
Authorization: Bearer YOUR_TOKEN
```

### Get OLand Price
```http
GET /api/oland/{olandId}/price
Authorization: Bearer YOUR_TOKEN
```

## OLand order delivery (Wizard only)

An order's parcels are minted one at a time and each result is saved as it happens (`ParcelMints`: `pending`, `submitting`,
`minted`, `not_minted`, `unknown`).

| Call | What it does |
|---|---|
| `POST /api/oland/orders/{orderId}/mint-retry` | Sends only parcels never sent or proven not minted. 409 `OLAND_MINT_NOTHING_TO_RETRY` if there are none. |
| `POST /api/oland/orders/{orderId}/parcels/{parcelId}/mint-check` | Body `{"transactionId":"..."}`: what a check on chain found for an `unknown` parcel. Empty means nothing was minted. 409 `OLAND_MINT_CHECK_NOT_EXPECTED` otherwise. |

## Error Responses

### OLand Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "OLand not found"
}
```

### Insufficient Funds
```json
{
  "result": null,
  "isError": true,
  "message": "Insufficient funds"
}
```

---

## Navigation

**← Previous:** [Solana API](Solana-API.md) | **Next:** [Cargo API](Cargo-API.md) →
