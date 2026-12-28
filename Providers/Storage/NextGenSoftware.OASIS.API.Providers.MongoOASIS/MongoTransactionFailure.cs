using System;
using System.Linq;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

internal static class MongoTransactionFailure
{
    // Only use before commit dispatch in an explicit transaction. This is a native
    // concurrency rejection, not an outage or permission to overwrite another store.
    internal static bool IsWriteConflict(Exception cause)
        => cause is MongoCommandException command && command.Code==112
            || cause is MongoWriteException write && write.WriteError?.Code==112 && write.WriteConcernError==null
            || cause is MongoBulkWriteException bulk && bulk.WriteErrors.Count!=0 && bulk.WriteErrors.All(error=>error.Code==112) && bulk.WriteConcernError==null
            // The unit of work read a different concrete-type catalogue than the one its write commits against.
            || cause is Repositories.MongoConcreteEnrolmentChangedException
            // The server marks every error that aborted the transaction before commit and is safe to rerun.
            || cause is MongoException labelled && labelled.HasErrorLabel("TransientTransactionError");
}
