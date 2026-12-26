# Runtimes API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Runtime Management](#runtime-management)
- [Runtime Operations](#runtime-operations)
- [Error Responses](#error-responses)

## Overview

The Runtimes API provides runtime environment management for the STAR ecosystem. It handles execution environments for OAPPs.

## Runtime Management

### Get All Runtimes
```http
GET /api/runtimes
Authorization: Bearer YOUR_TOKEN
```

### Get Runtime by ID
```http
GET /api/runtimes/{runtimeId}
Authorization: Bearer YOUR_TOKEN
```

### Create Runtime
```http
POST /api/runtimes
Authorization: Bearer YOUR_TOKEN
```

### Update Runtime
```http
PUT /api/runtimes/{runtimeId}
Authorization: Bearer YOUR_TOKEN
```

### Delete Runtime
```http
DELETE /api/runtimes/{runtimeId}
Authorization: Bearer YOUR_TOKEN
```

## Runtime Operations

### Publish a runtime ZIP

Send an authenticated `POST /api/runtimes/publish-release` as `multipart/form-data`. Include `Name`, `Version` and the ZIP file in `Archive`. Optional fields are `Description` and `LaunchTarget`, a relative path inside the ZIP. The request size limit is 2 GiB.

Check the response envelope for errors before using `result.runtimeId`. When `changed` is true, the ID identifies the newly registered release. When `changed` is false, STAR kept the existing release at `previousVersion`, which must equal or exceed the requested version. In both cases `version` names the requested version. STAR reads the selected release by sequence before confirming either outcome. The ZIP must contain a file and match the recorded size when known. STAR checks every file against its declared uncompressed length and CRC during extraction and readback. HTTP 400 can indicate a damaged upload or failed verification of a saved release. If verification fails after saving, check the existing release before retrying.

If publication is interrupted, check the saved runtime and its version history before retrying. Verify the published ZIP with `GET /api/starnet/runtimes/{runtimeId}/package?version={versionSequence}`. Use the numeric sequence from the release DNA, distinct from the display version. A missing package returns HTTP 404. A stored runtime ZIP that fails verification returns HTTP 422 without a download. Ask the publisher to restore the package.

### Start Runtime
```http
POST /api/runtimes/{runtimeId}/start
Authorization: Bearer YOUR_TOKEN
```

### Stop Runtime
```http
POST /api/runtimes/{runtimeId}/stop
Authorization: Bearer YOUR_TOKEN
```

### Get Runtime Status
```http
GET /api/runtimes/{runtimeId}/status
Authorization: Bearer YOUR_TOKEN
```

## Error Responses

### Runtime Not Found
```json
{
  "result": null,
  "isError": true,
  "message": "Runtime not found"
}
```

---

## Navigation

**← Previous:** [Templates API](Templates-API.md) | **Next:** [Parks API](Parks-API.md) →
