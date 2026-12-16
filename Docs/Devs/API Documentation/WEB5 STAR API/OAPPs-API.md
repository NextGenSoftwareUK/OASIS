# OAPPs API

## 📋 **Table of Contents**

- [Overview](#overview)
- [OAPP Management](#oapp-management)
- [OAPP Operations](#oapp-operations)
- [Error Responses](#error-responses)

## Overview

The OAPPs API manages OASIS applications in the STAR catalogue, from draft creation through package publication.

## OAPP Management

### Get All OAPPs
```http
GET /api/oapps
Authorization: Bearer YOUR_TOKEN
```

### Get OAPP by ID
```http
GET /api/oapps/{oappId}
Authorization: Bearer YOUR_TOKEN
```

### Create OAPP
```http
POST /api/oapps
Authorization: Bearer YOUR_TOKEN
```

### Update OAPP
```http
PUT /api/oapps/{oappId}
Authorization: Bearer YOUR_TOKEN
```

### Delete OAPP
```http
DELETE /api/oapps/{oappId}
Authorization: Bearer YOUR_TOKEN
```

## OAPP Operations

### Publish OAPP
```http
POST /api/oapps/{oappId}/publish
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{"registerOnSTARNET":true,"uploadToCloud":false,"generateBinary":true,"edit":false}
```

### Unpublish OAPP
```http
POST /api/oapps/{oappId}/unpublish
Authorization: Bearer YOUR_TOKEN
```

### Republish OAPP
```http
POST /api/oapps/{oappId}/republish
Authorization: Bearer YOUR_TOKEN
Content-Type: application/json

{}
```

The [Track 11 work log](../../../WIP/STARNET/STARNET_STORE_E2E_WORK_LOG.md) tracks a separate deployment action and its runtime contract.

## Error Responses

### OAPP Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "OAPP not found"
}
```

---

## Navigation

**← Previous:** [Chapters API](Chapters-API.md) | **Next:** [Templates API](Templates-API.md) →
