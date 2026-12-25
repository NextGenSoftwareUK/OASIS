using System;
using MongoDB.Bson;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Linq;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Infrastructure.Singleton;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Interfaces;
using Avatar = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Avatar;
using AvatarDetail = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.AvatarDetail;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories
{
    public partial class AvatarRepository : IAvatarRepository
    {
        private MongoDbContext _dbContext;
        private readonly Func<bool> _retainAccountHistory;
        private readonly Func<TimeSpan> _accountReadTimeout;

        public void EnsurePublicIdentityIndexes()
        {
            _dbContext.Avatar.Indexes.CreateOne(new CreateIndexModel<Avatar>(
                Builders<Avatar>.IndexKeys.Ascending(x => x.HolonId), new CreateIndexOptions { Unique = true, Name = "oasis_avatar_public_identity" }));
            _dbContext.AvatarDetail.Indexes.CreateOne(new CreateIndexModel<AvatarDetail>(
                Builders<AvatarDetail>.IndexKeys.Ascending(x => x.HolonId), new CreateIndexOptions { Unique = true, Name = "oasis_avatar_detail_public_identity" }));
        }

        public async Task EnsurePublicIdentityIndexesAsync()
        {
            await _dbContext.Avatar.Indexes.CreateOneAsync(new CreateIndexModel<Avatar>(
                Builders<Avatar>.IndexKeys.Ascending(x => x.HolonId), new CreateIndexOptions { Unique = true, Name = "oasis_avatar_public_identity" }));
            await _dbContext.AvatarDetail.Indexes.CreateOneAsync(new CreateIndexModel<AvatarDetail>(
                Builders<AvatarDetail>.IndexKeys.Ascending(x => x.HolonId), new CreateIndexOptions { Unique = true, Name = "oasis_avatar_detail_public_identity" }));
        }

        public AvatarRepository(MongoDbContext dbContext,Func<bool> retainAccountHistory=null,Func<TimeSpan> accountReadTimeout=null)
        {
            SerializerRegister.GetInstance().RegisterGuidBsonSerializer();
            SerializerRegister.GetInstance().RegisterMetaDataDictionarySerializer();
            SerializerRegister.GetInstance().RegisterSTARNETDNADiscriminator();
            _dbContext = dbContext;
            _retainAccountHistory=retainAccountHistory ?? (()=>false);
            _accountReadTimeout=accountReadTimeout ?? (()=>TimeSpan.FromSeconds(10));
        }

        public Task<OASISResult<Avatar>> AddAsync(Avatar avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar,avatar,false,false,retainAccountHistory:_retainAccountHistory());

        public Task<OASISResult<AvatarDetail>> AddAsync(AvatarDetail avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.AvatarDetail,avatar,false,false,retainAccountHistory:_retainAccountHistory());

        public OASISResult<Avatar> Add(Avatar avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar,avatar,false,true,retainAccountHistory:_retainAccountHistory()).GetAwaiter().GetResult();

        public OASISResult<AvatarDetail> Add(AvatarDetail avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.AvatarDetail,avatar,false,true,retainAccountHistory:_retainAccountHistory()).GetAwaiter().GetResult();

        public async Task<OASISResult<Avatar>> GetAvatarAsync(Guid id)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.HolonId == id);
                result.Result = await MongoAccountReadDeadline.RunAsync(_accountReadTimeout(), token => _dbContext.Avatar.FindLive(filter).FirstOrDefaultAsync(token));
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (!result.IsLoaded) result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: {ex}", ex);
            }

            return result;
        }

        public OASISResult<Avatar> GetAvatar(Guid id)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.HolonId == id);
                result.Result = _dbContext.Avatar.FindLive(filter).FirstOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (!result.IsLoaded) result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatar method in AvatarRepository loading Avatar. Reason: {ex}", ex);
            }

            return result;
        }

        public OASISResult<Avatar> GetAvatar(Expression<Func<Avatar, bool>> expression)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                var filter = Builders<Avatar>.Filter.Where(expression);
                var matches = _dbContext.Avatar.FindLive(filter).Limit(2).ToList();
                if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                result.Result = matches.SingleOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (!result.IsLoaded) result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatar method in AvatarRepository loading Avatar. Reason: {ex}", ex);
                if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
            }

            return result;
        }
        
        public async Task<OASISResult<Avatar>> GetAvatarAsync(Expression<Func<Avatar, bool>> expression)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                var filter = Builders<Avatar>.Filter.Where(expression);
                var matches = await MongoAccountReadDeadline.RunAsync(_accountReadTimeout(), token => _dbContext.Avatar.FindLive(filter).Limit(2).ToListAsync(token));
                if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                result.Result = matches.SingleOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (!result.IsLoaded) result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: {ex}", ex);
                if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
            }

            return result;
        }
        
        //TODO: Upgrade all methods to OASISResult ASAP.
        public async Task<OASISResult<Avatar>> GetAvatarAsync(string username)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                //TODO: Find out how mongo sorts descending by date! It works for non async fine (below)!
                //FilterDefinition<Avatar> filter = Builders<Avatar>.Sort.Descending(x => x.CreatedDate).(x => x.Username == username);
                FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.Username == username);
                //return await _dbContext.Avatar.FindAsync(filter).Result.FirstOrDefaultAsync();
                List<Avatar> avatars = await _dbContext.Avatar.FindLiveAsync(filter).Result.ToListAsync();

                //Temp workaround till can find out how mongo sorts async collections!
                avatars.Sort((x, y) => x.CreatedDate.CompareTo(y.CreatedDate));
                avatars.Reverse();

                if (avatars.Count > 0)
                    result.Result = avatars[0];
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: {ex}");
            }

            return result;
        }

        public OASISResult<Avatar> GetAvatar(string username)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.Username == username);
                result.Result = _dbContext.Avatar.FindLive(filter).SortByDescending(x => x.CreatedDate).FirstOrDefault();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatar method in AvatarRepository loading Avatar. Reason: {ex}");
            }

            return result;
        }

        public async Task<OASISResult<Avatar>> GetAvatarAsync(string username, string password)
        {
            OASISResult<Avatar> result = new OASISResult<Avatar>();

            try
            {
                FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.Username == username);
                Avatar avatar = await _dbContext.Avatar.FindLiveAsync(filter).Result.FirstOrDefaultAsync();

                if (avatar != null && password != avatar.Password)
                    return null;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error in GetAvatarAsync method in AvatarRepository loading Avatar. Reason: {ex}");
            }

            return result;
        }

        //public OASISResult<Avatar> GetAvatar(string username, string password)
        //{
        //    OASISResult<Avatar> result = new OASISResult<Avatar>();

        //    try
        //    {
        //        FilterDefinition<Avatar> filter = Builders<Avatar>.Filter.Where(x => x.Username == username);
        //        Avatar avatar = _dbContext.Avatar.FindAsync(filter).Result.FirstOrDefault();

        //        if (avatar != null && password != avatar.Password)
        //            OASISErrorHandling.HandleError(ref result, $"Error in GetAvatar method in AvatarRepository loading Avatar. Reason: Avatar Password Is Incorrect.");
        //        else
        //            result.Result = avatar;
        //    }
        //    catch
        //    {
        //        OASISErrorHandling.HandleError(ref result, $"Error in GetAvatar method in AvatarRepository loading Avatar. Reason: {ex}");
        //    }

        //    return result;
        //}

        public async Task<OASISResult<IEnumerable<Avatar>>> GetAvatarsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<Avatar>>();
            try
            {
                result.Result = await _dbContext.Avatar.FindLive(x => version == 0 || x.Version == version).ToListAsync();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar list lookup failed.", ex);
            }
            return result;
        }

        public OASISResult<IEnumerable<Avatar>> GetAvatars(int version = 0)
        {
            var result = new OASISResult<IEnumerable<Avatar>>();
            try
            {
                result.Result = _dbContext.Avatar.FindLive(x => version == 0 || x.Version == version).ToList();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar list lookup failed.", ex);
            }
            return result;
        }

        public Task<OASISResult<Avatar>> UpdateAsync(Avatar avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar,avatar,true,false,retainAccountHistory:_retainAccountHistory());

        public Task<OASISResult<AvatarDetail>> UpdateAsync(AvatarDetail avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.AvatarDetail,avatar,true,false,retainAccountHistory:_retainAccountHistory());

        public OASISResult<AvatarDetail> GetAvatarDetail(Expression<Func<AvatarDetail, bool>> expression)
        {
            var result = new OASISResult<AvatarDetail>();
            try
            {
                var matches = _dbContext.AvatarDetail.FindLive(expression).Limit(2).ToList();
                if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                result.Result = matches.SingleOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (result.Result == null) result.Message = "Avatar detail not found";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar detail lookup failed.", ex);
                if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
            }
            return result;
        }

        public async Task<OASISResult<AvatarDetail>> GetAvatarDetailAsync(Expression<Func<AvatarDetail, bool>> expression)
        {
            var result = new OASISResult<AvatarDetail>();
            try
            {
                var matches = await _dbContext.AvatarDetail.FindLive(expression).Limit(2).ToListAsync();
                if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                result.Result = matches.SingleOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (result.Result == null) result.Message = "Avatar detail not found";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar detail lookup failed.", ex);
                if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
            }
            return result;
        }

        public async Task<OASISResult<AvatarDetail>> GetAvatarDetailAsync(Guid id)
        {
            OASISResult<AvatarDetail> result = new OASISResult<AvatarDetail>();

            try
            {
                var filter = Builders<AvatarDetail>.Filter.Where(x => x.HolonId == id);
                result.Result = await _dbContext.AvatarDetail.FindLive(filter).FirstOrDefaultAsync();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (result.Result == null) result.Message = "Avatar detail not found";
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Error occured loading avatar detail in MongoDBOASIS Provider in AvatarRepository.GetAvatarDetailAsync. Reason: {e}", e);
            }

            return result;
        }

        public OASISResult<AvatarDetail> GetAvatarDetail(Guid id)
        {
            OASISResult<AvatarDetail> result = new OASISResult<AvatarDetail>();

            try
            {
                var filter = Builders<AvatarDetail>.Filter.Where(x => x.HolonId == id);
                result.Result = _dbContext.AvatarDetail.FindLive(filter).FirstOrDefault();
                result.IsLoaded = result.Result != null;
                result.LoadedCount = result.IsLoaded ? 1 : 0;
                if (result.Result == null) result.Message = "Avatar detail not found";
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Error occured loading avatar detail in MongoDBOASIS Provider in AvatarRepository.GetAvatarDetail. Reason: {e}", e);
            }

            return result;
        }

        public async Task<OASISResult<AvatarDetail>> GetAvatarDetailAsync(string username)
        {
            OASISResult<AvatarDetail> result = new OASISResult<AvatarDetail>();

            try
            {
                var filter = Builders<AvatarDetail>.Filter.Where(x => x.Username == username);
                result.Result = await _dbContext.AvatarDetail.FindLive(filter).FirstOrDefaultAsync();

                if (result.Result == null)
                    OASISErrorHandling.HandleError(ref result, "Avatar Not Found");
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Error occured loading avatar detail in MongoDBOASIS Provider in AvatarRepository.GetAvatarDetailAsync. Reason: {e}");
            }

            return result;
        }

        public OASISResult<AvatarDetail> GetAvatarDetail(string username)
        {
            OASISResult<AvatarDetail> result = new OASISResult<AvatarDetail>();

            try
            {
                var filter = Builders<AvatarDetail>.Filter.Where(x => x.Username == username);
                result.Result = _dbContext.AvatarDetail.FindLive(filter).FirstOrDefault();

                if (result.Result == null)
                    OASISErrorHandling.HandleError(ref result, "Avatar Not Found");
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Error occured loading avatar detail in MongoDBOASIS Provider in AvatarRepository.GetAvatarDetail. Reason: {e}");
            }

            return result;
        }

        public async Task<OASISResult<IEnumerable<AvatarDetail>>> GetAvatarDetailsAsync(int version = 0)
        {
            var result = new OASISResult<IEnumerable<AvatarDetail>>();
            try
            {
                result.Result = await _dbContext.AvatarDetail.FindLive(x => version == 0 || x.Version == version).ToListAsync();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar detail list lookup failed.", ex);
            }
            return result;
        }

        public OASISResult<IEnumerable<AvatarDetail>> GetAvatarDetails(int version = 0)
        {
            var result = new OASISResult<IEnumerable<AvatarDetail>>();
            try
            {
                result.Result = _dbContext.AvatarDetail.FindLive(x => version == 0 || x.Version == version).ToList();
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar detail list lookup failed.", ex);
            }
            return result;
        }

        public OASISResult<Avatar> Update(Avatar avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.Avatar,avatar,true,true,retainAccountHistory:_retainAccountHistory()).GetAwaiter().GetResult();

        public OASISResult<AvatarDetail> Update(AvatarDetail avatar)
            => MongoNativeRecordWriter.SaveAsync(_dbContext.AvatarDetail,avatar,true,true,retainAccountHistory:_retainAccountHistory()).GetAwaiter().GetResult();

        public Task<OASISResult<bool>> DeleteAsync(Guid id, bool softDelete = true) => MongoTransactionRetryByResult.RunAsync(() => DeleteGraphAsync(id, softDelete, false));
        public Task<OASISResult<bool>> DeleteDetailAsync(Guid id, bool softDelete = true) => MongoTransactionRetryByResult.RunAsync(() => DeleteGraphAsync(id, softDelete, true));

        private async Task<OASISResult<bool>> DeleteGraphAsync(Guid id, bool softDelete, bool detailOnly)
        {
            var result = new OASISResult<bool>();
            Core.Objects.AvatarTombstone tombstone = null;
            try
            {
                using var session = await _dbContext.MongoClient.StartSessionAsync();
                session.StartTransaction(new TransactionOptions(readConcern:ReadConcern.Snapshot,writeConcern:WriteConcern.WMajority.With(journal:true)));
                bool commitAttempted = false;
                var retainHistory=_retainAccountHistory();
                try
                {
                    if (detailOnly)
                    {
                        var matches = await _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).Limit(2).ToListAsync();
                        if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                        var detail = matches.SingleOrDefault() ?? throw new MissingDeletionIdentityException("Avatar detail deletion matched no persisted identity.");
                        if (softDelete)
                        {
                            if (detail.DeletedDate != DateTime.MinValue) throw new StorageLifecycleConflictException("Avatar detail is already soft deleted.");
                            detail.IsActive = false;
                            detail.DeletedDate = DateTime.UtcNow;
                            await PatchAccountLifecycleAsync(session,_dbContext.AvatarDetail,detail.Id,SoftDeletionPatch<AvatarDetail>(detail.DeletedDate,null,false),retainHistory,false);
                        }
                        else
                        {
                            var write = await _dbContext.AvatarDetail.DeleteOneAsync(session, x => x.Id == detail.Id);
                            if (!write.IsAcknowledged || write.DeletedCount != 1) throw new InvalidOperationException("Detail hard deletion was not acknowledged.");
                            await DeleteVersionRecordsAsync(session, _dbContext.AvatarDetail, detail.Id);
                        }
                    }
                    else
                    {
                        var avatar = await _dbContext.Avatar.FindLive(session, x => x.HolonId == id).FirstOrDefaultAsync();
                        if (avatar == null) throw new MissingDeletionIdentityException("Avatar deletion matched no persisted identity.");
                        if (softDelete)
                        {
                            if (avatar.DeletedDate != DateTime.MinValue)
                                throw new StorageLifecycleConflictException("Avatar is already soft deleted.");
                            var detail = await _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).FirstOrDefaultAsync();
                            if (detail == null) throw new StorageLifecycleConflictException("Avatar exists but its detail is missing; no pair deletion was written.");
                            if (detail.DeletedDate != DateTime.MinValue) throw new StorageLifecycleConflictException("Avatar detail is already soft deleted.");
                            var deletedDate = DateTime.UtcNow;
                            var actor = string.IsNullOrEmpty(avatar.DeletedByAvatarId) ? Guid.Empty : Guid.Parse(avatar.DeletedByAvatarId);
                            tombstone = new Core.Objects.AvatarTombstone(id, deletedDate, actor);
                            avatar.IsActive = false;
                            detail.IsActive = false;
                            avatar.DeletedByAvatarId = actor.ToString();
                            detail.DeletedByAvatarId = actor.ToString();
                            avatar.DeletedDate = deletedDate;
                            detail.DeletedDate = deletedDate;
                            await PatchAccountLifecycleAsync(session,_dbContext.Avatar,avatar.Id,SoftDeletionPatch<Avatar>(deletedDate,actor.ToString(),true),retainHistory,false);
                            await PatchAccountLifecycleAsync(session,_dbContext.AvatarDetail,detail.Id,SoftDeletionPatch<AvatarDetail>(deletedDate,actor.ToString(),true),retainHistory,false);
                        }
                        else
                        {
                            var detailKey = (await _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).FirstOrDefaultAsync())?.Id;
                            var avatarWrite = await _dbContext.Avatar.DeleteOneAsync(session, x => x.HolonId == id);
                            var detailWrite = await _dbContext.AvatarDetail.DeleteOneAsync(session, x => x.HolonId == id);
                            if (!avatarWrite.IsAcknowledged || avatarWrite.DeletedCount != 1 || !detailWrite.IsAcknowledged)
                                throw new InvalidOperationException("Permanent deletion was not acknowledged.");
                            await DeleteVersionRecordsAsync(session, _dbContext.Avatar, avatar.Id);
                            await DeleteVersionRecordsAsync(session, _dbContext.AvatarDetail, detailKey);
                        }
                    }
                    commitAttempted = true;
                    await session.CommitTransactionAsync();
                    result.Result = true;
                    result.IsDeleted = true;
                    if (tombstone != null) AvatarTombstoneEvidence.Attach(result, tombstone);
                }
                catch (Exception ex)
                {
                    Exception evidence = commitAttempted
                        ? new MongoTransactionReconciliationException(session.ServerSession.Id.ToJson(), session.WrappedCoreSession.CurrentTransaction.TransactionNumber, ex)
                        : ex;
                    if (ex is MissingDeletionIdentityException)
                    {
                        result.IsError = true; result.ErrorCode = OASISResultErrorCodes.RecordNotFound; result.Message = ex.Message;
                    }
                    else
                    {
                        OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion failed.", evidence);
                        if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
                        else if (ex is StorageLifecycleConflictException || !commitAttempted && MongoTransactionFailure.IsWriteConflict(ex)) result.ErrorCode = StorageLifecycleConflictException.ErrorCode;
                    }
                    if (session.IsInTransaction) await session.AbortTransactionAsync();
                }
            }
            catch (Exception ex)
            {
                HandleDeletionSessionFailure(ref result, ex);
            }
            return result;
        }

        public OASISResult<bool> Delete(Guid id, bool softDelete = true) => MongoTransactionRetryByResult.Run(() => DeleteGraph(id, softDelete, false));
        public OASISResult<bool> DeleteDetail(Guid id, bool softDelete = true) => MongoTransactionRetryByResult.Run(() => DeleteGraph(id, softDelete, true));

        private OASISResult<bool> DeleteGraph(Guid id, bool softDelete, bool detailOnly)
        {
            var result = new OASISResult<bool>();
            Core.Objects.AvatarTombstone tombstone = null;
            try
            {
                using var session = _dbContext.MongoClient.StartSession();
                session.StartTransaction(new TransactionOptions(readConcern:ReadConcern.Snapshot,writeConcern:WriteConcern.WMajority.With(journal:true)));
                bool commitAttempted = false;
                var retainHistory=_retainAccountHistory();
                try
                {
                    if (detailOnly)
                    {
                        var matches = _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).Limit(2).ToList();
                        if (matches.Count > 1) throw new StorageIdentityAmbiguousException();
                        var detail = matches.SingleOrDefault() ?? throw new MissingDeletionIdentityException("Avatar detail deletion matched no persisted identity.");
                        if (softDelete)
                        {
                            if (detail.DeletedDate != DateTime.MinValue) throw new StorageLifecycleConflictException("Avatar detail is already soft deleted.");
                            detail.IsActive = false;
                            detail.DeletedDate = DateTime.UtcNow;
                            PatchAccountLifecycleAsync(session,_dbContext.AvatarDetail,detail.Id,SoftDeletionPatch<AvatarDetail>(detail.DeletedDate,null,false),retainHistory,true).GetAwaiter().GetResult();
                        }
                        else
                        {
                            var write = _dbContext.AvatarDetail.DeleteOne(session, x => x.Id == detail.Id);
                            if (!write.IsAcknowledged || write.DeletedCount != 1) throw new InvalidOperationException("Detail hard deletion was not acknowledged.");
                            DeleteVersionRecordsAsync(session, _dbContext.AvatarDetail, detail.Id).GetAwaiter().GetResult();
                        }
                    }
                    else
                    {
                        var avatar = _dbContext.Avatar.FindLive(session, x => x.HolonId == id).FirstOrDefault();
                        if (avatar == null) throw new MissingDeletionIdentityException("Avatar deletion matched no persisted identity.");
                        if (softDelete)
                        {
                            if (avatar.DeletedDate != DateTime.MinValue)
                                throw new StorageLifecycleConflictException("Avatar is already soft deleted.");
                            var detail = _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).FirstOrDefault();
                            if (detail == null) throw new StorageLifecycleConflictException("Avatar exists but its detail is missing; no pair deletion was written.");
                            if (detail.DeletedDate != DateTime.MinValue) throw new StorageLifecycleConflictException("Avatar detail is already soft deleted.");
                            var deletedDate = DateTime.UtcNow;
                            var actor = string.IsNullOrEmpty(avatar.DeletedByAvatarId) ? Guid.Empty : Guid.Parse(avatar.DeletedByAvatarId);
                            tombstone = new Core.Objects.AvatarTombstone(id, deletedDate, actor);
                            avatar.IsActive = false;
                            detail.IsActive = false;
                            avatar.DeletedByAvatarId = actor.ToString();
                            detail.DeletedByAvatarId = actor.ToString();
                            avatar.DeletedDate = deletedDate;
                            detail.DeletedDate = deletedDate;
                            PatchAccountLifecycleAsync(session,_dbContext.Avatar,avatar.Id,SoftDeletionPatch<Avatar>(deletedDate,actor.ToString(),true),retainHistory,true).GetAwaiter().GetResult();
                            PatchAccountLifecycleAsync(session,_dbContext.AvatarDetail,detail.Id,SoftDeletionPatch<AvatarDetail>(deletedDate,actor.ToString(),true),retainHistory,true).GetAwaiter().GetResult();
                        }
                        else
                        {
                            var detailKey = _dbContext.AvatarDetail.FindLive(session, x => x.HolonId == id).FirstOrDefault()?.Id;
                            var avatarWrite = _dbContext.Avatar.DeleteOne(session, x => x.HolonId == id);
                            var detailWrite = _dbContext.AvatarDetail.DeleteOne(session, x => x.HolonId == id);
                            if (!avatarWrite.IsAcknowledged || avatarWrite.DeletedCount != 1 || !detailWrite.IsAcknowledged)
                                throw new InvalidOperationException("Permanent deletion was not acknowledged.");
                            DeleteVersionRecordsAsync(session, _dbContext.Avatar, avatar.Id).GetAwaiter().GetResult();
                            DeleteVersionRecordsAsync(session, _dbContext.AvatarDetail, detailKey).GetAwaiter().GetResult();
                        }
                    }
                    commitAttempted = true;
                    session.CommitTransaction();
                    result.Result = true;
                    result.IsDeleted = true;
                    if (tombstone != null) AvatarTombstoneEvidence.Attach(result, tombstone);
                }
                catch (Exception ex)
                {
                    Exception evidence = commitAttempted
                        ? new MongoTransactionReconciliationException(session.ServerSession.Id.ToJson(), session.WrappedCoreSession.CurrentTransaction.TransactionNumber, ex)
                        : ex;
                    if (ex is MissingDeletionIdentityException)
                    {
                        result.IsError = true; result.ErrorCode = OASISResultErrorCodes.RecordNotFound; result.Message = ex.Message;
                    }
                    else
                    {
                        OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion failed.", evidence);
                        if (ex is StorageIdentityAmbiguousException) result.ErrorCode = OASISResultErrorCodes.AmbiguousIdentity;
                        else if (ex is StorageLifecycleConflictException || !commitAttempted && MongoTransactionFailure.IsWriteConflict(ex)) result.ErrorCode = StorageLifecycleConflictException.ErrorCode;
                    }
                    if (session.IsInTransaction) session.AbortTransaction();
                }
            }
            catch (Exception ex)
            {
                HandleDeletionSessionFailure(ref result, ex);
            }
            return result;
        }

        public OASISResult<bool> Delete(Expression<Func<Avatar, bool>> expression, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var lookup = GetAvatar(expression);
                if (lookup.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<Avatar, bool>(lookup);
                var avatar = lookup.Result;
                if (avatar == null)
                {
                    return MissingDeletionIdentity();
                }
                return Delete(avatar.HolonId, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion selector failed.", ex);
                return result;
            }
        }
        
        public async Task<OASISResult<bool>> DeleteAsync(Expression<Func<Avatar, bool>> expression, bool softDelete = true)
        {
            var result = new OASISResult<bool>();
            try
            {
                var lookup = await GetAvatarAsync(expression);
                if (lookup.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<Avatar, bool>(lookup);
                var avatar = lookup.Result;
                if (avatar == null)
                {
                    return MissingDeletionIdentity();
                }
                return await DeleteAsync(avatar.HolonId, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion selector failed.", ex);
                return result;
            }
        }

        public async Task<OASISResult<bool>> DeleteAsync(string providerKey, bool softDelete = true)
        {
            var invalid=ValidateDeletionNativeKey(providerKey);
            if(invalid!=null) return invalid;
            var result = new OASISResult<bool>();
            try
            {
                var avatar = await _dbContext.Avatar.FindLive(x => x.Id == providerKey).FirstOrDefaultAsync();
                if (avatar == null)
                {
                    return MissingDeletionIdentity();
                }
                return await DeleteAsync(avatar.HolonId, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion selector failed.", ex);
                return result;
            }
        }

        public OASISResult<bool> Delete(string providerKey, bool softDelete = true)
        {
            var invalid=ValidateDeletionNativeKey(providerKey);
            if(invalid!=null) return invalid;
            var result = new OASISResult<bool>();
            try
            {
                var avatar = _dbContext.Avatar.FindLive(x => x.Id == providerKey).FirstOrDefault();
                if (avatar == null)
                {
                    return MissingDeletionIdentity();
                }
                return Delete(avatar.HolonId, softDelete);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "MongoDB avatar deletion selector failed.", ex);
                return result;
            }
        }

        // Permanent deletion removes the account's whole history, including its version records.
        private static Task DeleteVersionRecordsAsync<TNative>(IClientSessionHandle session, IMongoCollection<TNative> family, string nativeId)
        {
            if (string.IsNullOrEmpty(nativeId) || !ObjectId.TryParse(nativeId, out var key)) return Task.CompletedTask;
            var raw = family.Database.GetCollection<BsonDocument>(family.CollectionNamespace.CollectionName, family.Settings);
            return MongoHolonVersionStore.DeleteAsync(raw, key, session);
        }
    }
}
