using System;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

/// <summary>Q58: a MongoDB native read that uses a refused operator, returns more than its bound, or drops the identity.</summary>
public sealed class MongoNativeReadRefusedException : Exception
{
    public MongoNativeReadRefusedException(string message, Exception cause = null) : base(message, cause) { }
}
