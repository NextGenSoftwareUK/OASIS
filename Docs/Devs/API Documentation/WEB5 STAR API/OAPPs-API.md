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

### Deploy a published OAPP and check its status

Use the authenticated owner's WEB4 bearer token and the exact OAPP record ID. Read the positive integer `versionSequence` from the published STAR DNA. A semantic version such as `1.0.0` is a different field. Send no body.

```http
POST /api/oapps/{id}/runtime/{versionSequence}
GET /api/oapps/{id}/runtime/{versionSequence}
```

POST records a private runtime target holon for the release. STAR reads the published archive, checks its root OAPPDNA.json against the release and records a SHA-256 digest. Registration never executes uploaded code. GET reads the stored target. The lifecycle is `queued` → `running` → `done` or `failed`. Confirm the same target ID, owner, OAPP, sequence, runtime `star-declarative-v1` and `packageSha256` on readback. Only `done` confirms registration.

After a lost response, read the target before retrying POST. A repeated registration of an unchanged package returns the same target. A missing target returns 404, an unpublished or mismatched release returns 409, and unconfirmed storage returns 503. A failed archive check returns `OAPP_PACKAGE_UNCONFIRMED`. Review the release before retrying.

The WEB5 SDK methods are `star.oAPPs.deployOAPPRuntime({ id, versionSequence })` and `star.oAPPs.getOAPPRuntime({ id, versionSequence })`. The gRPC operations are `DeployOappRuntime` and `GetOappRuntime` with `version` set to the sequence. GraphQL exposes the `oAPPsDeployOAPPRuntime` mutation and `oAPPsGetOAPPRuntime` query. In MCP use `web5_api_routes` to find the templates and `web5_api_call` with the two path parameters.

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
