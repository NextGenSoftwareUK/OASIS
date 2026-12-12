using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    private ConcreteReadScope concreteQuerySource;
    private ConcreteReadScope OpenConcreteReadScope(bool pointOnly=false,CancellationToken token=default,
        bool querySource=false,bool deferSourceProof=false)
        =>new ConcreteReadScope(this,pointOnly,token,querySource,deferSourceProof);
    // A database that was never created holds no rows, so there is no concrete locator to prove
    // and a window that selects nothing must not create the file.
    private bool IsStoreUncreated()
    {
        var connection=(SqliteConnection)_dbContext.Database.GetDbConnection();
        if(connection.State==ConnectionState.Open)return false;
        var options=new SqliteConnectionStringBuilder(connection.ConnectionString);
        return options.Mode!=SqliteOpenMode.Memory&&options.DataSource.Length>0&&options.DataSource!=":memory:"
            &&!options.DataSource.StartsWith("file:",StringComparison.Ordinal)&&!File.Exists(options.DataSource);
    }
    private string ConcreteSql(string sql)
        =>(concreteQuerySource??throw new InvalidOperationException("Native selected SQL requires its concrete source owner.")).WrapSelect(sql);
    private sealed class ConcreteReadScope:IDisposable
    {
        private readonly HolonRepository owner;
        private readonly SqliteConnection connection;
        private readonly CancellationToken token;
        private readonly bool opened,pointOnly;
        private readonly SqliteTransaction transaction;
        private readonly SqliteTransaction ownedTransaction;
        private readonly IDbContextTransaction enlisted;
        private readonly IDisposable exclusive;
        private readonly ConcreteReadScope previousSource;
        private bool installed;
        private SqliteConcreteTypeStorage store;
        private CosmicConcreteTypeCatalog catalog;
        private SqliteCqlReadBudget proofBudget;
        private bool initialized,sourceValidated,disposed;
        internal ConcreteReadScope(HolonRepository owner,bool pointOnly,CancellationToken token,bool querySource,bool deferSourceProof)
        {
            this.owner=owner;this.pointOnly=pointOnly;this.token=token;token.ThrowIfCancellationRequested();
            exclusive=owner._dbContext.GetService<IConcurrencyDetector>().EnterCriticalSection();
            try
            {
                connection=(SqliteConnection)owner._dbContext.Database.GetDbConnection();opened=connection.State!=ConnectionState.Open;
                if(opened)owner._dbContext.Database.OpenConnection();
                var existing=owner._dbContext.Database.CurrentTransaction;
                if(existing==null)
                {
                    ownedTransaction=connection.BeginTransaction(IsolationLevel.Serializable,deferred:true);
                    enlisted=owner._dbContext.Database.UseTransaction(ownedTransaction);transaction=ownedTransaction;
                }
                else transaction=existing.GetDbTransaction() as SqliteTransaction
                    ??throw new SqliteCqlConsistencyException("Concrete reads require the actual SQLite enlisted owner.");
                if(!ReferenceEquals(transaction.Connection,connection)||transaction.IsolationLevel!=IsolationLevel.Serializable)
                    throw new SqliteCqlConsistencyException("Concrete proof and selected rows require one serializable native snapshot.");
                if(!pointOnly&&!deferSourceProof)EnsureSource();
                if(querySource){previousSource=owner.concreteQuerySource;owner.concreteQuerySource=this;installed=true;}
            }
            catch(Exception cause)
            {try{Dispose();}catch(Exception cleanup){throw new AggregateException(cause,cleanup);}throw;}
        }
        private void Check()
        {if(disposed)throw new ObjectDisposedException(nameof(ConcreteReadScope));token.ThrowIfCancellationRequested();proofBudget?.Check();}
        private void EnsureCatalog()
        {
            Check();if(initialized)return;
            using var budget=new SqliteCqlReadBudget(connection,token);proofBudget=budget;
            try
            {
            // Authoritative metadata is read on this operation's same native
            // snapshot, so another process cannot create an invisible partition.
            using var schema=connection.CreateCommand();schema.Transaction=transaction;
            schema.CommandText="SELECT EXISTS (SELECT 1 FROM sqlite_master WHERE type='table' AND name='CosmicConcreteTypeCatalog')";
            if(Convert.ToInt64(schema.ExecuteScalar())==0)
            {
                // No catalogue cannot silently turn a protected locator into a
                // flat row, including for a model-free Count/Take(0) source.
                using var absent=connection.CreateCommand();absent.Transaction=transaction;
                absent.CommandText="SELECT EXISTS (SELECT 1 FROM main.Holon AS h JOIN json_each(CASE WHEN json_valid(h.MetaDataJson) THEN h.MetaDataJson ELSE '{}' END) AS m WHERE m.key COLLATE BINARY=$route)";
                absent.Parameters.AddWithValue("$route",CosmicConcreteTypeRoute.MetadataKey);
                if(Convert.ToInt64(absent.ExecuteScalar())!=0)
                    throw new InvalidDataException("A concrete locator exists without its authoritative native catalog.");
                initialized=true;return;
            }
                var identity=SqliteStorageIdentity.Read(connection,transaction);
                store=new SqliteConcreteTypeStorage(connection,transaction,identity,Check);
                catalog=store.ReadCatalog();Check();initialized=true;
            }
            finally{proofBudget=null;}
        }
        private void Validate(IReadOnlyCollection<Guid> ids=null)
        {
            using var budget=new SqliteCqlReadBudget(connection,token);proofBudget=budget;
            try{store.ValidateIntegrity(catalog,ids);Check();}finally{proofBudget=null;}
        }
        private void EnsureSource()
        {EnsureCatalog();if(sourceValidated)return;if(store!=null)Validate();sourceValidated=true;}
        internal void RequireSourceProof()=>EnsureSource();
        internal CosmicConcreteTypeCatalog RequireConcreteCatalog()
        {EnsureCatalog();return catalog??throw new InvalidDataException("The actual native owner has no enrolled concrete catalog.");}
        internal void AdmitManifests(IEnumerable<CosmicConcreteTypeManifest> required)
        {
            if(required==null)throw new ArgumentNullException(nameof(required));
            var values=required.ToArray();if(values.Length==0)return;
            EnsureCatalog();
            if(catalog==null||values.Any(value=>!catalog.Manifests.Any(actual=>actual.Fingerprint==value.Fingerprint)))
                throw new NotSupportedException("The selected concrete model must be explicitly enrolled in this actual native catalog.");
        }
        internal void AdmitSet<T>(CosmicSetQueryPlan<T> plan) where T:IHolon
        {
            if(plan==null)return;
            AdmitManifests(plan.Query.Anchor.ConcreteTypeManifests);
            AdmitManifests(plan.Query.RightInput.Anchor.ConcreteTypeManifests);
            AdmitSet(plan.LeftSet);AdmitSet(plan.RightSet);
        }
        internal void AdmitProjectedSet<T,TResult>(CosmicProjectedSetPlan<T,TResult> plan) where T:IHolon
        {
            if(plan==null)return;
            if(plan.Left!=null)AdmitManifests(plan.Left.Query.Source.ConcreteTypeManifests);
            if(plan.Right!=null)AdmitManifests(plan.Right.Query.Source.ConcreteTypeManifests);
            AdmitSet(plan.LeftIdentity?.Source);AdmitSet(plan.RightIdentity?.Source);
            AdmitProjectedSet(plan.LeftSet);AdmitProjectedSet(plan.RightSet);
        }
        internal IQueryable<HolonModel> Rows
        {
            get
            {
                EnsureSource();
                return catalog==null||catalog.Routes.Count==0?owner._dbContext.Holons
                    :owner._dbContext.Holons.FromSqlRaw(store.WrapSelect("SELECT h.* FROM Holon AS h",catalog));
            }
        }
        internal IQueryable<HolonModel> PointRows
        {get{Check();return pointOnly?owner._dbContext.Holons:Rows;}}
        internal string WrapSelect(string sql)
        {EnsureSource();return catalog==null||catalog.Routes.Count==0?sql:store.WrapSelect(sql,catalog);}
        internal string ExplainSql(string sql)
        {EnsureCatalog();return catalog==null||catalog.Routes.Count==0?sql:store.WrapSelect(sql,catalog);}
        // Point/key owners first read their canonical envelope under this same
        // snapshot. Unrouted legacy records perform no catalog/identity read.
        internal HolonModel HydratePoint(HolonModel row)
        {
            Check();if(row==null||!pointOnly)return row;
            var marker=CosmicConcreteTypeRoute.ReadFrom(owner.GetHolonFromEntity(row));
            if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
            if(marker.Result==null)return row;
            EnsureCatalog();if(catalog==null)throw new InvalidDataException("A routed point has no authoritative native catalog.");
            var route=catalog.Resolve(marker.Result);
            Validate(new[]{Guid.Parse(row.Id)});
            var full=owner._dbContext.Holons.FromSqlRaw("SELECT p.* FROM \""+route.PartitionName
                +"\" AS p JOIN main.Holon AS h ON h.Id=p.Id WHERE h.Id={0}",row.Id).AsNoTracking().SingleOrDefault();
            if(full==null||full.ProviderRevisionId!=row.ProviderRevisionId)
                throw new InvalidDataException("The routed point and native full payload do not share the captured revision.");
            return full;
        }
        internal void MoveCapturedWrittenPayload(HolonModel row)
        {
            var marker=CosmicConcreteTypeRoute.ReadFrom(owner.GetHolonFromEntity(row));
            if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
            if(marker.Result==null)return;
            // Its caller has already captured the actual existing route or
            // admitted an explicit trusted new capture before intent hashing.
            if(catalog==null||store==null)throw new InvalidDataException("An existing routed write lost its captured native catalog.");
            var route=catalog.Resolve(marker.Result);
            store.MoveWrittenPayload(catalog,Guid.Parse(row.Id),route);
        }
        internal void DeleteCapturedPayload(HolonModel previous)
        {
            if(previous==null)return;
            var marker=CosmicConcreteTypeRoute.ReadFrom(owner.GetHolonFromEntity(previous));
            if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
            if(marker.Result==null)return;
            if(catalog==null||store==null)throw new InvalidDataException("A routed deletion lost its actual native catalog.");
            store.DeletePayload(catalog,Guid.Parse(previous.Id),catalog.Resolve(marker.Result));
        }
        internal void ValidateWrittenPayloads(IEnumerable<HolonModel> rows)
        {
            var ids=rows.Where(row=>
            {
                var marker=CosmicConcreteTypeRoute.ReadFrom(owner.GetHolonFromEntity(row));
                if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
                return marker.Result!=null;
            }).Select(row=>Guid.Parse(row.Id)).ToArray();
            if(ids.Length!=0)Validate(ids);
        }
        internal OASISResult<T> Complete<T>(OASISResult<T> result)
        {
            Check();if(result==null||result.IsError||!result.IsLoaded)return result;
            // Archived rows are already full snapshots and must never be replaced
            // by current payloads. They still fence their actual native store.
            void Observe(IHolon row)
            {
                var marker=CosmicConcreteTypeRoute.ReadFrom(row);
                if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
                if(marker.Result==null)return;
                EnsureCatalog();if(catalog==null)throw new InvalidDataException("A full routed snapshot has no enrolled catalog.");
                catalog.Resolve(marker.Result);
            }
            if(result.Result is IHolon row)Observe(row);
            else if(result.Result is IEnumerable<IHolon> rows)foreach(var value in rows)Observe(value);
            if(catalog!=null&&catalog.Routes.Count!=0)
            {result.MetaData??=new();result.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]=catalog.StorageIdentity.BindingFingerprint;}
            return result;
        }
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            // Read-owned transactions dispose/rollback only their own reservation.
            // A caller's held transaction remains live and is never committed here.
            var failures=new List<Exception>();
            if(installed)
            {
                if(!ReferenceEquals(owner.concreteQuerySource,this))failures.Add(new InvalidOperationException("Native source owners were disposed out of order."));
                else owner.concreteQuerySource=previousSource;
            }
            foreach(var resource in new IDisposable[]{enlisted,ownedTransaction})
                try{resource?.Dispose();}catch(Exception cause){failures.Add(cause);}
            if(opened)try{owner._dbContext.Database.CloseConnection();}catch(Exception cause){failures.Add(cause);}
            try{exclusive?.Dispose();}catch(Exception cause){failures.Add(cause);}
            if(failures.Count!=0)throw new AggregateException(failures);
        }
    }
}
