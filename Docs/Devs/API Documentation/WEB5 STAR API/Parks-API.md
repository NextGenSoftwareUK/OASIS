# Parks API

A park is a real-world park or natural space, stored as a holon of type `Park`.

All routes are under `/api/parks` on the STAR API. Writes need `Authorization: Bearer <token>`.

## Routes

| Route | What it does |
|---|---|
| `GET /api/parks` | Parks the caller can read |
| `GET /api/parks/{id}` | One park |
| `GET /api/parks/nearby?latitude=&longitude=&radiusKm=10` | Parks within the radius |
| `GET /api/parks/by-type/{type}` | Parks with that `parkType` |
| `GET /api/parks/load-all-for-avatar` | Parks the caller created |
| `POST /api/parks` | Creates a park |
| `PUT /api/parks/{id}` | Updates a park; only the avatar that created it |
| `DELETE /api/parks/{id}` | Deletes a park |

## Create or update

The body carries every field. An update replaces them all.

```json
{
  "name": "Hyde Park",
  "description": "Royal park in central London",
  "parkName": "Hyde Park",
  "parkType": "urban",
  "latitude": 51.5073,
  "longitude": -0.1657,
  "radiusInMetres": 800,
  "address": "",
  "city": "London",
  "country": "UK",
  "postalCode": "W2 2UH",
  "isPublic": true
}
```

`name` is required. `parkName` defaults to `name`.

## Not available yet

`create`, `{id}/load`, `load-from-path`, `load-from-published`, `{id}/publish`, `{id}/download`, `{id}/versions`,
`{id}/version/{version}`, `{id}/edit`, `{id}/unpublish`, `{id}/republish`, `{id}/activate`, `{id}/deactivate` and
`search` answer `501 Not Implemented` with `isError: true`.

## gRPC and GraphQL

`RestParksService` and the generated GraphQL operations call the same routes. The `SocialService` park calls do not
carry parks and say so.

---

## Navigation
