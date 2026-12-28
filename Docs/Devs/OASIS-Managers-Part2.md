# OASIS Managers Complete Guide - Part 2

## Additional Managers

### 4. HolonManager

The `HolonManager` handles all holon-related operations in the OASIS system.

#### Key Features:
- **Holon Lifecycle**: Create, read, update, delete holons
- **Hierarchical Structure**: Manage parent-child relationships
- **Search Operations**: Search holons by various criteria
- **Provider Integration**: Works with all OASIS providers
- **Data Persistence**: Saves holon data across multiple storage providers

#### Main Methods:

```csharp
// Holon Management
public async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon)
public async Task<OASISResult<IHolon>> LoadHolonAsync(Guid id)
public async Task<OASISResult<List<IHolon>>> LoadAllHolonsAsync()
public async Task<OASISResult<List<IHolon>>> LoadHolonsForParentAsync(Guid parentId)
public async Task<OASISResult<HolonsByIds>> LoadHolonsByIdsAsync(IEnumerable<Guid> ids, Guid avatarId, bool includePublic = true,
    ProviderType providerType = ProviderType.Default, bool systemRead = false)

// Holon Search
public async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams)
public async Task<OASISResult<List<IHolon>>> SearchHolonsAsync(string searchTerm)
```

#### Who the list loaders read for

`LoadAllHolons`, `LoadHolonsForParent` and `LoadHolonsByMetaData` (sync and async) take the reader as `avatarId` and
return only what that avatar may see: their own holons, holons shared with them (directly, through a group or through a
parent's grant) and, with `includePublic: true`, public holons, each cut down to the fields they may read. A Wizard sees
everything. Leaving `avatarId` out (`Guid.Empty`) is an anonymous read: public holons only. API code passes the
authenticated caller. OASIS's own internal reads (object graphs, indexes, managers that apply their own access rules)
pass `systemRead: true`, which returns every matching holon; never use it for a request made on a caller's behalf.

#### Loading several holons by id

Use `LoadHolonsByIdsAsync` instead of calling `LoadHolonAsync` in a loop. It takes up to 1,000 ids and the same reader arguments as the
list loaders, and returns the holons without children, in the order asked:

- `Holons`: the holons the reader may see, cut down to the fields they may read.
- `MissingIds`: ids that have no holon.
- `DeletedIds`: soft-deleted holons the reader could otherwise see (see below). Empty when the call asks for deleted records.
- `RefusedIds`: holons that exist but that the reader may not see. This tells you that they exist, so do not pass it on to the reader.

If any id could not be read, the whole call is an error. An empty answer that does not confirm that the holon is absent is also an
error (`HOLON_LOOKUP_INCONCLUSIVE`), never a missing id. MongoDB, PostgreSQL, SQLite and Neo4j answer up to 200 ids in one query; other
providers are read one holon at a time.

#### Soft-deleted holons and avatars

The public loads of `HolonManager` and `AvatarManager` leave soft-deleted records out: by id, provider key, username or email, for a
parent, in lists, in search, in the batch read and among loaded children.

- A load of one deleted record returns no record, `IsError = true` and the error code `DeletedRecords.ErrorCode`
  (`OASIS_RECORD_DELETED`). It is not `RecordNotFound`, because the id is still in use.
  An API answers both with 404; `DeletedRecords.IsNothingToShow(errorCode)` covers the two.
- Lists drop deleted records without an error. A live child of a deleted holon can still be loaded by itself.
- To read deleted records as well, wrap the one load that needs them. Ask only where the deleted record itself matters, such as
  saves, deletes, restores and history:

```csharp
var stored = await DeletedRecords.ReadAsync(() => HolonManager.Instance.LoadHolonAsync(id));
bool isDeleted = stored.Result?.IsDeleted == true;
```

Signing in with a deleted account answers exactly like a wrong password, and its refresh, reset and verification tokens are refused.

#### Usage Example:

```csharp
// Create a new holon
var holon = new Holon
{
    Name = "My Holon",
    Description = "A sample holon",
    HolonType = HolonType.Holon
};

var saveResult = await HolonManager.Instance.SaveHolonAsync(holon);

if (!saveResult.IsError && saveResult.Result != null)
{
    Console.WriteLine($"Holon created with ID: {saveResult.Result.Id}");
}

// Search holons
var searchResult = await HolonManager.Instance.SearchHolonsAsync("sample");

if (!searchResult.IsError && searchResult.Result != null)
{
    var holons = searchResult.Result;
    Console.WriteLine($"Found {holons.Count} holons");
}
```

### 5. NFTManager

The `NFTManager` handles all NFT-related operations across multiple blockchain providers.

#### Key Features:
- **NFT Management**: Create, transfer, and manage NFTs
- **Multi-Provider Support**: Works with all blockchain providers
- **Metadata Management**: Handle NFT metadata and properties
- **Ownership Tracking**: Track NFT ownership and transfers

#### Main Methods:

```csharp
// NFT Management
public async Task<OASISResult<INFT>> CreateNFTAsync(INFT nft)
public async Task<OASISResult<INFT>> TransferNFTAsync(Guid nftId, Guid fromAvatarId, Guid toAvatarId)
public async Task<OASISResult<List<INFT>>> GetNFTsForAvatarAsync(Guid avatarId)

// NFT Operations
public async Task<OASISResult<bool>> MintNFTAsync(INFT nft, Guid avatarId)
public async Task<OASISResult<bool>> BurnNFTAsync(Guid nftId)
```

#### Usage Example:

```csharp
// Create an NFT
var nft = new NFT
{
    Name = "My NFT",
    Description = "A sample NFT",
    ImageUrl = "https://example.com/image.png",
    OwnerId = avatarId
};

var createResult = await NFTManager.Instance.CreateNFTAsync(nft);

if (!createResult.IsError && createResult.Result != null)
{
    Console.WriteLine($"NFT created with ID: {createResult.Result.Id}");
}

// Get NFTs for avatar
var nftsResult = await NFTManager.Instance.GetNFTsForAvatarAsync(avatarId);

if (!nftsResult.IsError && nftsResult.Result != null)
{
    var nfts = nftsResult.Result;
    Console.WriteLine($"Avatar has {nfts.Count} NFTs");
}
```

### 6. SearchManager

The `SearchManager` provides comprehensive search capabilities across the OASIS system.

#### Key Features:
- **Global Search**: Search across all OASIS data
- **Provider-Specific Search**: Search within specific providers
- **Advanced Filtering**: Complex search criteria and filters
- **Performance Optimization**: Efficient search algorithms

#### Main Methods:

Searches run as a caller. `SearchForCallerAsync` returns only the holons the caller may read, cut down to the fields
they may read, and other avatars as public directory entries (id, username, first and last name), never tokens, password
hashes or key material. A caller id is required (`Guid.Empty` is refused). The unscoped `Search` and `SearchAsync` are
internal to Core, for OASIS's own reads.

```csharp
// Search as the caller
public async Task<OASISResult<ISearchResults>> SearchForCallerAsync(Guid callerId, ISearchParams searchParams, ProviderType providerType = ProviderType.Default, bool recursive = true)
// AvatarManager: avatars by username or name, as the caller may see them
public async Task<OASISResult<IEnumerable<IAvatar>>> SearchAvatarsAsync(Guid callerId, string searchTerm, ProviderType providerType = ProviderType.Default)
public async Task<OASISResult<ISearchResults>> SearchHolonsAsync(string searchTerm)

// Advanced Search
public async Task<OASISResult<ISearchResults>> SearchWithFiltersAsync(ISearchParams searchParams, List<ISearchFilter> filters)
public async Task<OASISResult<ISearchResults>> SearchByProviderAsync(ISearchParams searchParams, ProviderType providerType)
```

#### Usage Example:

```csharp
// Search avatars
var searchParams = new SearchParams
{
    SearchTerm = "john",
    SearchType = SearchType.Avatar
};

var searchResult = await SearchManager.Instance.SearchForCallerAsync(callerId, searchParams);

if (!searchResult.IsError && searchResult.Result != null)
{
    var results = searchResult.Result;
    Console.WriteLine($"Found {results.SearchResultAvatars.Count} avatars");
}

// Advanced search with filters
var filters = new List<ISearchFilter>
{
    new SearchFilter { Field = "Email", Value = "@example.com", Operator = SearchOperator.Contains }
};

var advancedSearchResult = await SearchManager.Instance.SearchWithFiltersAsync(searchParams, filters);
```

### 7. CacheManager

The `CacheManager` provides caching capabilities for improved performance.

#### Key Features:
- **Memory Caching**: In-memory caching for frequently accessed data
- **Distributed Caching**: Support for distributed cache systems
- **Cache Invalidation**: Automatic cache invalidation
- **Performance Optimization**: Reduces database and API calls

#### Main Methods:

```csharp
// Cache Operations
public async Task<OASISResult<T>> GetAsync<T>(string key)
public async Task<OASISResult<bool>> SetAsync<T>(string key, T value, TimeSpan? expiration = null)
public async Task<OASISResult<bool>> RemoveAsync(string key)
public async Task<OASISResult<bool>> ClearAsync()
```

#### Usage Example:

```csharp
// Cache avatar data
var avatar = await AvatarManager.Instance.LoadAvatarAsync(avatarId);

if (!avatar.IsError && avatar.Result != null)
{
    // Cache the avatar for 1 hour
    await CacheManager.Instance.SetAsync($"avatar_{avatarId}", avatar.Result, TimeSpan.FromHours(1));
}

// Retrieve from cache
var cachedAvatar = await CacheManager.Instance.GetAsync<IAvatar>($"avatar_{avatarId}");

if (!cachedAvatar.IsError && cachedAvatar.Result != null)
{
    Console.WriteLine($"Retrieved avatar from cache: {cachedAvatar.Result.Username}");
}
```

### 8. EmailManager

The `EmailManager` handles email operations and notifications.

#### Key Features:
- **Email Sending**: Send emails to users
- **Template Support**: Email templates and formatting
- **Notification System**: Automated notifications
- **Email Validation**: Email address validation

#### Main Methods:

```csharp
// Email Operations
public async Task<OASISResult<bool>> SendEmailAsync(string to, string subject, string body)
public async Task<OASISResult<bool>> SendTemplateEmailAsync(string to, string templateName, object data)
public async Task<OASISResult<bool>> ValidateEmailAsync(string email)
```

#### Usage Example:

```csharp
// Send welcome email
var emailResult = await EmailManager.Instance.SendEmailAsync(
    "user@example.com",
    "Welcome to OASIS",
    "Welcome to the OASIS platform!"
);

if (!emailResult.IsError && emailResult.Result)
{
    Console.WriteLine("Welcome email sent successfully");
}

// Send template email
var templateData = new { Username = "john_doe", ActivationLink = "https://example.com/activate" };
var templateResult = await EmailManager.Instance.SendTemplateEmailAsync(
    "user@example.com",
    "welcome_template",
    templateData
);
```

## Manager Integration Patterns

### 🔄 **Data Flow Patterns**

#### **Avatar → Wallet → Key Pattern**
```csharp
// 1. Load avatar
var avatarResult = await AvatarManager.Instance.LoadAvatarAsync(username);

// 2. Get wallet for avatar
var walletResult = await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(avatarResult.Result.Id, ProviderType.EthereumOASIS);

// 3. Get keys for wallet
var keysResult = KeyManager.GetProviderPrivateKeysForAvatarById(avatarResult.Result.Id, ProviderType.EthereumOASIS);
```

#### **Holon → Search → Cache Pattern**
```csharp
// 1. Search holons
var searchResult = await SearchManager.Instance.SearchHolonsAsync("sample");

// 2. Cache results
if (!searchResult.IsError && searchResult.Result != null)
{
    await CacheManager.Instance.SetAsync("search_results", searchResult.Result, TimeSpan.FromMinutes(30));
}

// 3. Load specific holon
var holonResult = await HolonManager.Instance.LoadHolonAsync(holonId);
```

### 🎯 **Best Practices by Use Case**

#### **User Registration Flow**
```csharp
// 1. Create avatar
var avatarResult = await AvatarManager.Instance.SaveAvatarAsync(avatar);

// 2. Create wallet
var walletResult = await WalletManager.Instance.CreateWalletAsync(avatarResult.Result.Id, ProviderType.EthereumOASIS);

// 3. Send welcome email
var emailResult = await EmailManager.Instance.SendEmailAsync(avatar.Email, "Welcome", "Welcome to OASIS!");
```

#### **NFT Creation Flow**
```csharp
// 1. Create NFT
var nftResult = await NFTManager.Instance.CreateNFTAsync(nft);

// 2. Cache NFT data
await CacheManager.Instance.SetAsync($"nft_{nftResult.Result.Id}", nftResult.Result);

// 3. Search for similar NFTs
var searchResult = await SearchManager.Instance.SearchHolonsAsync(nft.Name);
```

## Performance Optimization

### 🚀 **Caching Strategy**
- **Frequently accessed data**: Cache for longer periods
- **User-specific data**: Cache with user ID as key
- **Search results**: Cache with search parameters as key

### 🚀 **Search Optimization**
- **Use specific search terms**: More targeted searches
- **Filter results**: Use filters to narrow down results
- **Cache search results**: Avoid repeated searches

### 🚀 **Database Optimization**
- **Batch operations**: Group multiple operations
- **Provider selection**: Use most efficient provider
- **Connection pooling**: Reuse database connections

## Error Handling Patterns

### 🔧 **Consistent Error Handling**
```csharp
public async Task<OASISResult<T>> PerformOperationAsync<T>()
{
    var result = new OASISResult<T>();
    
    try
    {
        // Perform operation
        var operationResult = await SomeOperationAsync();
        
        if (!operationResult.IsError)
        {
            result.Result = operationResult.Result;
            result.IsError = false;
            result.Message = "Operation completed successfully";
        }
        else
        {
            OASISErrorHandling.HandleError(ref result, $"Operation failed: {operationResult.Message}");
        }
    }
    catch (Exception ex)
    {
        result.Exception = ex;
        OASISErrorHandling.HandleError(ref result, $"Error in PerformOperationAsync: {ex.Message}");
    }
    
    return result;
}
```

## Related Documentation

- [OASIS Managers Complete Guide](OASIS-Managers-Complete-Guide.md)
- [Wallet Management System](Wallet-Management-System.md)
- Provider Management
- Transaction Management
- Security Best Practices

---

*Last updated: December 2024*
*Version: 1.0*
