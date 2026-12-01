using System;
using System.IO;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Context
{
    public class DataContext : DbContext
    {
        public DbSet<AvatarModel> Avatars { get; set; }
        public DbSet<AvatarWalletStore> AvatarWalletStores { get; set; }
        public DbSet<AvatarDetailModel> AvatarDetails { get; set; }
        public DbSet<HolonModel> Holons { get; set; }

        //private string _defaultDbPath => "OASISSqlLiteDb.db";

        //private string GetDefaultDbConnectionString()
        //{
        //    return $"Data Source={_defaultDbPath}";
        //}

        private string DbPath = "";
        private string _connectionString = "";
        private readonly bool _heldNativeTransactionOwner;

        /// <summary>A context dedicated to one explicitly held COSMIC native transaction. Its
        /// connection is bound to that SQLite transaction; an ambient System.Transactions scope is
        /// bridged only by the COSMIC session enlistment (O06), never by this connection.</summary>
        internal static DataContext ForHeldNativeTransaction(string connectionString)
            => new DataContext(connectionString, true);

        private DataContext(string connectionString, bool heldNativeTransactionOwner) : this(connectionString)
            => _heldNativeTransactionOwner = heldNativeTransactionOwner;

        public DataContext(string connectionString)
        {
            _connectionString = connectionString;
            var folder = Environment.SpecialFolder.LocalApplicationData;
            // Create: on Linux the folder may not exist yet, and without it GetFolderPath returns an empty string.
            var path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);

            //Default DB Path if no connectionstring is passed in.
            DbPath = $"{path}{System.IO.Path.DirectorySeparatorChar}Database{System.IO.Path.DirectorySeparatorChar}OASISSqlLiteDb.sqlite";
        }

        protected override void OnConfiguring(DbContextOptionsBuilder options)
        {
            // connect to sqlite database
            if (string.IsNullOrEmpty(_connectionString))
            {
                // SQLite creates the database file but not its directory.
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(DbPath)!);
                options.UseSqlite($"Data Source={DbPath}");
            }
            else
            {
                CreateDatabaseDirectory(_connectionString);
                options.UseSqlite(_connectionString);
            }
            if (_heldNativeTransactionOwner)
                options.ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.AmbientTransactionWarning));
        }

        //protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        //{
        //    optionsBuilder.UseSqlite(GetDefaultDbConnectionString());
        //}

        /// <summary>SQLite creates a database file but not its directory, so a configured path such as /data/oasis.db
        /// fails with "unable to open database file" until the directory exists.</summary>
        private static void CreateDatabaseDirectory(string connectionString)
        {
            var settings = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);
            var file = settings.DataSource;
            if (string.IsNullOrEmpty(file) || file == ":memory:" || file.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                || settings.Mode is Microsoft.Data.Sqlite.SqliteOpenMode.Memory or Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly
                    or Microsoft.Data.Sqlite.SqliteOpenMode.ReadWrite)
                return;
            var directory = Path.GetDirectoryName(Path.GetFullPath(file));
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // SQLite does not retain DateTime.Kind. DeletedDate is UTC by contract;
            // keep its ticks and restore that kind at the materialization boundary.
            var deletionUtc=new ValueConverter<DateTime,DateTime>(
                value=>ValidateDeletionUtc(value),
                value=>value==DateTime.MinValue ? DateTime.MinValue:DateTime.SpecifyKind(value,DateTimeKind.Utc));
            modelBuilder.Entity<AvatarModel>().Property(row=>row.DeletedDate).HasConversion(deletionUtc);
            modelBuilder.Entity<AvatarDetailModel>().Property(row=>row.DeletedDate).HasConversion(deletionUtc);
            modelBuilder.Entity<HolonModel>().Property(row=>row.DeletedDate).HasConversion(deletionUtc);
            modelBuilder.Entity<AvatarWalletStore>().HasOne<AvatarModel>().WithMany()
                .HasForeignKey(wallet => wallet.AvatarId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<AvatarModel>().HasMany(a => a.RefreshTokens).WithOne()
                .HasForeignKey(t => t.AvatarId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<AvatarModel>().Navigation(a => a.RefreshTokens).AutoInclude();
            modelBuilder.Entity<RefreshTokenModel>().Property(t => t.StorageId).ValueGeneratedOnAdd();
            #region Child Entities Setting Up

             modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.HeartRates)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.Gifts)
                .WithOne(gift=>gift.AvatarDetail)
                .HasForeignKey(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.InventoryItems)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);

            modelBuilder.Entity<InventoryItemModel>()
                .Ignore("Children");

            // InventoryItemModel inherits the rich runtime STARNETHolon graph. Only the
            // inventory record fields belong in AvatarInventory; attempting to infer the
            // runtime interface graph makes EF reject the complete model before any SQLite
            // operation can run.
            var inventoryColumns = new HashSet<string>(InventoryItemModel.RelationalColumnNames,StringComparer.Ordinal);
            foreach (var property in typeof(InventoryItemModel).GetProperties())
                if (!inventoryColumns.Contains(property.Name))
                    modelBuilder.Entity<InventoryItemModel>().Ignore(property.Name);
            modelBuilder.Entity<InventoryItemModel>().Property(x=>x.ExtendedValueJson).IsRequired().HasDefaultValue("{}");
            modelBuilder.Entity<HolonModel>().Property(x=>x.PersistentValueJson).IsRequired().HasDefaultValue("{}");
            modelBuilder.Entity<AvatarModel>().Property(x=>x.HasAvatarType).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.CreatedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.CreatedDate).HasField("_createdDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<HolonModel>().Property(x=>x.ModifiedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.ModifiedDate).HasField("_modifiedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<HolonModel>().Property(x=>x.DeletedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.DeletedDate).HasField("_deletedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarModel>().Property(x=>x.CreatedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarModel>().Property(x=>x.CreatedDate).HasField("_createdDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarModel>().Property(x=>x.ModifiedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarModel>().Property(x=>x.ModifiedDate).HasField("_modifiedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarModel>().Property(x=>x.DeletedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarModel>().Property(x=>x.DeletedDate).HasField("_deletedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.CreatedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.CreatedDate).HasField("_createdDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.ModifiedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.ModifiedDate).HasField("_modifiedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.DeletedDateKind).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<AvatarDetailModel>().Property(x=>x.DeletedDate).HasField("_deletedDate").UsePropertyAccessMode(PropertyAccessMode.Field);
            modelBuilder.Entity<KarmaAkashicRecordModel>().Property(x=>x.SequenceIndex).HasDefaultValue(0).ValueGeneratedNever();
            modelBuilder.Entity<KarmaAkashicRecordModel>().Property(x=>x.DateKind).HasDefaultValue(0).ValueGeneratedNever();
            foreach(var property in new[]{"HasKarmaSource","HasKarmaEarntOrLost","HasKarmaTypePositive","HasKarmaTypeNegative","HasProvider"})
                modelBuilder.Entity<KarmaAkashicRecordModel>().Property<bool>(property).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<AvatarModel>().Property(x=>x.HasCreatedProviderType).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<AvatarModel>().Property(x=>x.HasCreatedOASISType).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.HasCreatedProviderType).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<HolonModel>().Property(x=>x.HasCreatedOASISType).HasDefaultValue(true).ValueGeneratedNever();
            modelBuilder.Entity<InventoryItemModel>().Property(x=>x.Image2DURI)
                .HasConversion(value=>value.OriginalString,value=>new Uri(value,UriKind.RelativeOrAbsolute));
            modelBuilder.Entity<InventoryItemModel>().Property(x=>x.Object3DURI)
                .HasConversion(value=>value.OriginalString,value=>new Uri(value,UriKind.RelativeOrAbsolute));
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.GeneKeys)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.Spells)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.Achievements)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.KarmaAkashicRecords)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.ProviderPrivateKey)
                .WithOne()
                .HasForeignKey(ob => ob.OwnerId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.ProviderPublicKey)
                .WithOne()
                .HasForeignKey(ob => ob.OwnerId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.ProviderWalletAddress)
                .WithOne()
                .HasForeignKey(ob => ob.OwnerId);
            
             modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.MetaData)
                .WithOne()
                .HasForeignKey(ob => ob.OwnerId);

             modelBuilder.Entity<AvatarDetailModel>()
                .HasMany(avatar => avatar.AvatarChakras)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarChakraModel>()
                .HasMany(ac => ac.GiftsUnlocked)
                .WithOne()
                .HasForeignKey(ob => ob.AvatarChakraId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarStatsModel>(avatar => avatar.Stats)
                .WithOne()
                .HasForeignKey<AvatarStatsModel>(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarAuraModel>(avatar => avatar.Aura)
                .WithOne()
                .HasForeignKey<AvatarAuraModel>(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarHumanDesignModel>(avatar => avatar.HumanDesign)
                .WithOne()
                .HasForeignKey<AvatarHumanDesignModel>(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarSkillsModel>(avatar => avatar.Skills)
                .WithOne()
                .HasForeignKey<AvatarSkillsModel>(ob => ob.AvatarId);
            
            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarAttributesModel>(avatar => avatar.Attributes)
                .WithOne()
                .HasForeignKey<AvatarAttributesModel>(ob => ob.AvatarId);

            modelBuilder.Entity<AvatarDetailModel>()
                .HasOne<AvatarSuperPowersModel>(avatar => avatar.SuperPowers)
                .WithOne()
                .HasForeignKey<AvatarSuperPowersModel>(ob => ob.AvatarId);

            // Complete one-to-one detail state belongs to every detail read,
            // including selectors, collections and read-modify-save operations.
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.Attributes).AutoInclude();
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.Aura).AutoInclude();
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.Skills).AutoInclude();
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.SuperPowers).AutoInclude();
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.HumanDesign).AutoInclude();
            modelBuilder.Entity<AvatarDetailModel>().Navigation(a=>a.Stats).AutoInclude();

            modelBuilder.Entity<AvatarChakraModel>()
                .HasOne<CrystalModel>(c => c.Crystal)
                .WithOne()
                .HasForeignKey<CrystalModel>(ob => ob.AvatarChakraId);

            modelBuilder.Entity<PlanetModel>()
                .HasMany(planet => planet.Moons)
                .WithOne()
                .HasForeignKey(ob => ob.ParentPlanetId);
            
            modelBuilder.Entity<SolarSystemModel>()
                .HasMany(ss => ss.Planets)
                .WithOne()
                .HasForeignKey(ob => ob.SolarSystemId);
            
            modelBuilder.Entity<SolarSystemModel>()
                .HasMany(ss => ss.Asteroids)
                .WithOne()
                .HasForeignKey(ob => ob.SolarSystemId);
            
            modelBuilder.Entity<SolarSystemModel>()
                .HasMany(ss => ss.Comets)
                .WithOne()
                .HasForeignKey(ob => ob.SolarSystemId);
            
            modelBuilder.Entity<SolarSystemModel>()
                .HasMany(ss => ss.Meteroids)
                .WithOne()
                .HasForeignKey(ob => ob.SolarSystemId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.SolarSystems)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Nebulas)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Stars)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Planets)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Asteroids)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Comets)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);
            
            modelBuilder.Entity<GalaxyModel>()
                .HasMany(galaxy => galaxy.Meteroids)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyId);

            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Galaxies)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.SolarSystems)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Stars)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Planets)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Asteroids)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Comets)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);
            
            modelBuilder.Entity<GalaxyClusterModel>()
                .HasMany(galaxy => galaxy.Meteroids)
                .WithOne()
                .HasForeignKey(ob => ob.GalaxyClusterId);

            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.GalaxyClusters)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.SolarSystems)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Nebulas)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Stars)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Planets)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Asteroids)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Comets)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            
            modelBuilder.Entity<UniverseModel>()
                .HasMany(universe => universe.Meteroids)
                .WithOne()
                .HasForeignKey(ob => ob.UniverseId);
            #endregion
            
            base.OnModelCreating(modelBuilder);
        }

        internal static DateTime ValidateDeletionUtc(DateTime value)
        {
            if(value!=DateTime.MinValue && value.Kind!=DateTimeKind.Utc)
                throw new ArgumentException("SQLite deletion timestamps must be UTC, or the empty DateTime.MinValue sentinel.");
            return value;
        }
    }
}
