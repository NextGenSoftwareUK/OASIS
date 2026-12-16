# Competition API

The STAR Competition API serves public leaderboards, leagues and tournaments. Authenticated avatars can read their own rank and stats and join an open tournament. The server persists ranking and tournament data through OASIS holon managers.

## Leaderboards and rank

Competition types include `PublishedSTARNETHolons`, `DownloadedSTARNETHolons` and `OAPPCreation`. Season values include `Weekly`, `Monthly`, `Quarterly` and `Yearly`.

```http
GET /api/competition/leaderboard/PublishedSTARNETHolons/Monthly?limit=50&offset=0
GET /api/competition/rank/{avatarId}/PublishedSTARNETHolons/Monthly
```

Read the signed-in avatar’s rank and statistics with its bearer token.

```http
GET /api/competition/my-rank/PublishedSTARNETHolons/Monthly
Authorization: Bearer YOUR_TOKEN

GET /api/competition/stats/PublishedSTARNETHolons/Monthly
Authorization: Bearer YOUR_TOKEN
```

An empty leaderboard returns an empty collection. A rank lookup for an unranked avatar returns `OASIS_RECORD_NOT_FOUND` in the result envelope.

## Leagues and tournaments

```http
GET /api/competition/leagues/{competitionType}/{seasonType}
GET /api/competition/league/{avatarId}/{competitionType}/{seasonType}
GET /api/competition/tournaments?competitionType=OAPPCreation
```

```http
GET /api/competition/my-league/{competitionType}/{seasonType}
Authorization: Bearer YOUR_TOKEN

POST /api/competition/tournaments/{tournamentId}/join?competitionType=OAPPCreation
Authorization: Bearer YOUR_TOKEN
```

A Wizard can publish the league list or save a tournament. The league request takes an array of league records. The tournament request takes one tournament record.

```http
PUT /api/competition/leagues/{competitionType}/{seasonType}
PUT /api/competition/tournaments
```

---

**← Previous:** [Quests API](Quests-API.md) | **Next:** [Chat API](../WEB4%20OASIS%20API/Chat-API.md) →
