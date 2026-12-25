using System;
using System.Collections.Generic;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities;
using Avatar = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Avatar;
using AvatarDetail = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.AvatarDetail;
using Holon = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories
{
    public class MongoDbContext
    {
        internal const string HolonCollectionName = "Holon";
        // MongoClient must be a singleton — creating multiple instances causes connection pool exhaustion
        private static readonly Dictionary<string, MongoClient> _clients = new();
        private static readonly object _lock = new();

        public IMongoClient MongoClient { get; set; }
        public IMongoDatabase MongoDB { get; set; }

        public MongoDbContext(string connectionString, string dbName)
        {
            lock (_lock)
            {
                if (!_clients.TryGetValue(connectionString, out var client))
                {
                    var settings = MongoClientSettings.FromConnectionString(connectionString);
                    settings.MaxConnectionPoolSize = 30;
                    // After an Atlas upgrade, failover or primary change a pooled connection can point at a node that is no
                    // longer the primary. Fail selection fast (the 30 s default hid it behind every request) and recycle
                    // idle and old pooled connections so the pool re-resolves the topology instead of holding stale ones.
                    // A timeout named in the connection string is the operator's choice and is kept.
                    if (!connectionString.Contains("serverSelectionTimeout", StringComparison.OrdinalIgnoreCase))
                        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(10);
                    if (!connectionString.Contains("connectTimeout", StringComparison.OrdinalIgnoreCase))
                        settings.ConnectTimeout = TimeSpan.FromSeconds(10);
                    settings.MaxConnectionIdleTime = TimeSpan.FromMinutes(5);
                    settings.MaxConnectionLifeTime = TimeSpan.FromMinutes(30);
                    client = NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleAwareMongo.Create(settings);
                    _clients[connectionString] = client;
                }
                MongoClient = client;
            }
            MongoDB = MongoClient.GetDatabase(dbName);
        }

        public IMongoCollection<AvatarDetail> AvatarDetail => MongoDB.GetCollection<AvatarDetail>("AvatarDetail");
       // public IMongoCollection<AvatarThumbnail> AvatarThumbnail => MongoDB.GetCollection<AvatarThumbnail>("Avatar");
        public IMongoCollection<Avatar> Avatar => MongoDB.GetCollection<Avatar>("Avatar");
        //public IMongoCollection<IHolon> Holon => MongoDB.GetCollection<IHolon>("Holon");
        public IMongoCollection<Holon> Holon => MongoDB.GetCollection<Holon>(HolonCollectionName);
        public IMongoCollection<SearchData> SearchData => MongoDB.GetCollection<SearchData>("SearchData");
    }
}