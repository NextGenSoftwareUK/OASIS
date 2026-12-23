# Search API

The authenticated WEB4 record-search endpoint is `POST /api/search`. Send the actual SearchParams JSON model. The API binds AvatarId to the signed-in caller; a body-supplied ID does not select another actor.

The source correction dated29November2026 shares this boundary across REST, gRPC and GraphQL. Its shipping build/native browser acceptance is recorded separately in Docs/WIP/HyperDrive-Providers/OPORTAL_DATA_SEARCH_2026-11-29.md. Source documentation is not proof that a deployed environment already runs the correction.

## Record query

```http
POST /api/search
Content-Type: application/json
Authorization: Bearer <your session token>
```

```json
{
  "searchOnlyForCurrentAvatar": true,
  "recursive": false,
  "searchGroups": [{
    "kind": "text",
    "searchQuery": "walk",
    "holonType": "All",
    "searchHolons": true,
    "searchAvatars": false,
    "holonSearchParams": {
      "searchAllFields": false,
      "name": true,
      "description": true,
      "metaData": false
    }
  }]
}
```

SearchGroups supplies the query. ParentId optionally scopes a parent; Recursive controls descendant searching where the provider supports it. Result child graphs are not eagerly loaded by this API. SearchOnlyForCurrentAvatar defaults to true and filters by the authenticated creator ID. A false value requests the provider's broader supported search scope; it does not change the caller identity or grant extra permissions.

FilterByMetaData optionally carries exact string key/value filters, for example `{"category":"nature"}`. The OPORTAL form requires a value when a key is entered and omits hidden fields when Metadata is unchecked. A blank value is not a documented key-existence query.

## Results and errors

The response is `OASISResult<ISearchResults>`: inspect `isError` and `message`; successful `result.searchResultHolons` and `result.searchResultAvatars` contain the matching records the caller may see.

Every search runs as the signed-in caller, whatever the body asks for:

- `searchResultHolons` holds only holons the caller may read (their own, public ones, and ones shared with them), cut down to the fields they may read.
- `searchResultAvatars` holds other avatars as public directory entries only: `id`, `username`, `firstName`, `lastName`, `isActive` and `createdDate`. The caller's own entry also carries `email`. Another avatar is matched only on its username and names; other avatar fields in a query are ignored, and a query that depends on anything else (metadata filters, ids, provider keys, number or date groups) returns only the caller's own avatar.
- No result ever carries a password hash, JWT, refresh token, reset or verification token, or wallet private key or recovery phrase (encrypted or not). The search manager removes them before any surface sees the result.

A genuine empty result is distinct from a missing result or failed backend. Provider errors remain errors even when legacy test-data configuration is enabled. Boundary errors include OASIS_SEARCH_PARAMS_REQUIRED, OASIS_SEARCH_AUTHENTICATION_REQUIRED, OASIS_SEARCH_PROVIDER_UNAVAILABLE, OASIS_SEARCH_NO_RESULT and OASIS_SEARCH_FAILED; an actual provider may return its own code.

## Existing transports

- REST retains GET /api/search/{searchParams} and GET /api/search/{searchParams}/{providerType}/{setGlobally} for existing clients. Use POST JSON for complex queries. Explicit provider/global selection is awaited and errors are returned.
- The WEB4 npm SDK's `client.search.search(parameters)` sends the same JSON body; no SDK method or DTO addition is needed for this correction.
- gRPC SearchService.Search retains avatar_id and search_only_for_current_avatar. Avatar identity is authenticated at execution. Its existing request does not carry complex text/metadata groups; this is not full REST query parity.
- GraphQL search retains avatarId and searchOnlyForCurrentAvatar. Authenticated execution does not trust avatarId as another caller. Provider failures become GraphQL errors instead of successful null data. The existing field does not expose full SearchParams query groups.
- `POST /api/avatar/search` and `POST /api/avatar/search/{providerType}/{setGlobally}` take the same SearchParams body and use this same caller boundary and result projection.
- MCP `web4_search` uses the same caller boundary and result projection for the authenticated MCP caller.

Sorting/ranking, price/network filters, suggestions, history and statistics routes previously shown here are not implemented by SearchController and are not part of this contract. They are not advertised as working endpoints.

[Controller](../../../../ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Controllers/SearchController.cs) · [Current provider/search status](../../../WIP/HyperDrive-Providers/CURRENT_STATUS.md)
