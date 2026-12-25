# Karma API

## 📋 **Table of Contents**

- [Overview](#overview)
- [Weightings & Voting](#weightings--voting)
- [Avatar Karma & Akashic Records](#avatar-karma--akashic-records)
- [Add / Remove Karma](#add--remove-karma)
- [Stats & History](#stats--history)

## Overview

The Karma API provides comprehensive karma management services for the OASIS ecosystem.

The WEB4 Karma API is backed by `KarmaController` and `KarmaManager`.  
It provides read/write karma operations, karma Akashic records, and analytics.

All endpoints live under:

```http
Base: /api/karma
```

All responses are wrapped in `OASISResult<T>`.

---

## Weightings & Voting

- **Get positive karma weighting**
  - `GET /api/karma/get-positive-karma-weighting/{karmaType}`
  - `GET /api/karma/get-positive-karma-weighting/{karmaType}/{providerType}/{setGlobally}`

- **Get negative karma weighting**
  - `GET /api/karma/get-negative-karma-weighting/{karmaType}`
  - `GET /api/karma/get-negative-karma-weighting/{karmaType}/{providerType}/{setGlobally}`

- **Vote for positive karma weighting**
  - `POST /api/karma/vote-for-positive-karma-weighting/{karmaType}/{weighting}`
  - `POST /api/karma/vote-for-positive-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}`

- **Vote for negative karma weighting**
  - `POST /api/karma/vote-for-negative-karma-weighting/{karmaType}/{weighting}`
  - `POST /api/karma/vote-for-negative-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}`

- **Set positive karma weighting**
  - `POST /api/karma/set-positive-karma-weighting/{karmaType}/{weighting}`
  - `POST /api/karma/set-positive-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}`

- **Set negative karma weighting**
  - `POST /api/karma/set-negative-karma-weighting/{karmaType}/{weighting}`
  - `POST /api/karma/set-negative-karma-weighting/{karmaType}/{weighting}/{providerType}/{setGlobally}`

> Weighting methods currently use `KarmaTypePositive` / `KarmaTypeNegative` enums and `ProviderType`.

---

## Avatar Karma & Akashic Records

- **Get total karma for avatar**
  - `GET /api/karma/get-karma-for-avatar/{avatarId}`
  - `GET /api/karma/get-karma-for-avatar/{avatarId}/{providerType}/{setGlobally}`
  - Uses `KarmaManager.GetKarmaAsync(avatarId)` via controller.
  - An avatar that has set `showKarma` to `false` in its privacy settings has its karma hidden from other avatars; the reply is an error result. The avatar itself and wizards can still read it.

- **Get karma Akashic records for avatar**
  - `GET /api/karma/get-karma-akashic-records-for-avatar/{avatarId}`
  - Returns `IEnumerable<IKarmaAkashicRecord>` from `AvatarDetail.KarmaAkashicRecords`, newest first.
  - Optional query arguments `limit` (default 100, at most 500) and `offset` (default 0) page the list. The same arguments apply to the `/{providerType}/{setGlobally}` overload.
  - The source title of added or removed karma may be at most 200 characters and the description at most 2000.

---

## Add / Remove Karma

These endpoints wrap the rich `AddKarmaToAvatarAsync` and `RemoveKarmaFromAvatarAsync` methods in `KarmaManager`.

- **Add karma to avatar**
  - `POST /api/karma/add-karma-to-avatar/{avatarId}`
  - Body: `AddRemoveKarmaToAvatarRequest`
  - Overload with provider activation:
    - `POST /api/karma/add-karma-to-avatar/{avatarId}/{providerType}/{setGlobally}`

- **Remove karma from avatar**
  - `POST /api/karma/remove-karma-from-avatar/{avatarId}`
  - Body: `AddRemoveKarmaToAvatarRequest`
  - Overload with provider activation:
    - `POST /api/karma/remove-karma-from-avatar/{avatarId}/{providerType}/{setGlobally}`

Each returns:

```csharp
OASISResult<KarmaAkashicRecord>
```

---

## Stats & History

- **Get karma stats for avatar**
  - `GET /api/karma/get-karma-stats/{avatarId}`
  - `GET /api/karma/get-karma-stats/{avatarId}/{providerType}/{setGlobally}`
  - Calls `KarmaManager.GetKarmaStatsAsync`
  - Returns `Dictionary<string, object>` with totals, distributions, and recent activity.
  - `totalEarned` and `totalSpent` add up the whole karma history: Akashic records plus any balance transaction that has no record.
  - `unrecordedKarma` is the part of `totalKarma` that no entry explains, for example karma from before history was kept. `totalEarned - totalSpent + unrecordedKarma` equals `totalKarma`.

- **Get your own karma activity feed**
  - `GET /api/karma/activity?limit=50&offset=0`
  - The signed-in avatar's full karma history, newest first. `limit` is 1 to 200.
  - Calls `KarmaManager.GetKarmaActivityAsync`
  - Each entry has `avatarId`, `date`, `karma`, `totalKarma`, `isPositive`, `activityType`, `sourceTitle`, `sourceDescription`, `sourceType`, `provider`, `webLink`, `transactionId` and `relatedEntityId`.
  - `transactionId` and `relatedEntityId` come from the balance transaction. `transactionId` is null for records written before transactions were kept.

- **Get karma history for avatar**
  - `GET /api/karma/get-karma-history/{avatarId}`
  - Optional query: `limit`, `offset` (if exposed)
  - `GET /api/karma/get-karma-history/{avatarId}/{providerType}/{setGlobally}`
  - Calls `KarmaManager.GetKarmaHistoryAsync`
  - Returns `List<KarmaTransaction>`: the balance ledger only. Use the activity feed for the karma history people should see.

### Ledger and Akashic record

The **ledger** is the list of balance transactions stored with the avatar's karma total; it keeps the total correct. The **Akashic record** is the karma history: what happened, why, and which OAPP or game it came from. `AddKarmaToAvatarAsync` and `RemoveKarmaFromAvatarAsync` write both. `AddKarmaAsync` and `DeductKarmaAsync` write the ledger only, so callers that award karma should use the first pair.

> The original generic `/api/karma` CRUD endpoints described in older docs are **not** part of `KarmaController`.  
> This file now reflects the actual controller methods implemented in the WEB4 OASIS WebAPI.


