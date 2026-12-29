using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.TestSupport;

/// <summary>One provider-independent baseline. Native factories use the same calls as model factories.
/// No chain contracts, fee ledgers, routing or crash-recovery depth belongs in this suite.</summary>
public static class CoreStorageConformance
{
    public const string Suite = "core-storage-v3";
    public const int ChecksPerMode = 50;
    // A private identity prevents provider exception text/data from becoming report diagnostics.
    private static readonly object ContractDiagnosticKey = new();
    public sealed class Report
    {
        public string SuiteVersion { get; set; } = Suite;
        public string Provider { get; set; } = "";
        public string Mode { get; set; } = "";
        public bool Synchronous { get; set; }
        public Guid OwnerId { get; set; } = Guid.NewGuid();
        public Guid RootId { get; set; } = Guid.NewGuid();
        public Guid ChildId { get; set; } = Guid.NewGuid();
        public Guid[] BatchIds { get; set; } = new[] { Guid.NewGuid(), Guid.NewGuid() };
        public Guid ImportId { get; set; } = Guid.NewGuid();
        public List<string> Passed { get; set; } = new();
        public List<string> Failed { get; set; } = new();
        /// <summary>Owner, username-delete, email-delete and three detail-delete fixtures.</summary>
        public Guid[] ExtraIds { get; set; } = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        public string CurrentCase { get; set; } = "initial";
        public string FailureType { get; set; } = "";
        public string FailureContract { get; set; } = "";
        public Dictionary<Guid,string> DeletionKinds { get; set; } = new();
        public List<Guid> HardCleanedFixtures { get; set; } = new();
        public string ExpectedDefaultDeletion { get; set; }
        public string CleanupScope { get; set; } = "point-and-raw-collection-interface-absence";
        public bool FixtureCleanupComplete { get; set; }
        public bool Succeeded { get; set; }
    }

    public static async Task<Report> RunAsync(IOASISStorageProvider p, string provider, string mode, bool sync,
        Func<Report,Task> checkpoint, Func<Guid,bool,Task<OASISResult<bool>>> cleanupSoftDeletedFixture = null, string expectedDefaultDeletion = null,
        Func<Guid,Guid,string,Task<bool>> observeNativeTombstone = null)
    {
        ArgumentNullException.ThrowIfNull(p);ArgumentNullException.ThrowIfNull(checkpoint);
        if (mode is not ("controlled" or "native")) throw new ArgumentException("Execution mode must be explicit.",nameof(mode));
        if(expectedDefaultDeletion!=null&&expectedDefaultDeletion is not ("soft" or "absent"))throw new ArgumentException("Unknown default deletion contract.",nameof(expectedDefaultDeletion));
        var r=new Report { Provider=provider,Mode=mode,Synchronous=sync,ExpectedDefaultDeletion=expectedDefaultDeletion };
        var marker="conformance-"+r.OwnerId.ToString("N");
        var avatar=new Avatar { Id=r.OwnerId,Username=marker,Email=marker+"@example.invalid",FirstName=marker,IsActive=true };
        var detail=new AvatarDetail { Id=r.OwnerId,Username=avatar.Username,Email=avatar.Email,Karma=17,XP=31 };
        var root=new Holon { Id=r.RootId,Name=marker,CreatedByAvatarId=r.OwnerId,MetaData=new() { ["conformance"]=marker } };
        var child=new Holon { Id=r.ChildId,Name=marker+"-child",CreatedByAvatarId=r.OwnerId };
        root.Children.Add(child);
        async Task Step(string name,Func<Task> operation)
        {
            r.CurrentCase=name;await checkpoint(r); // Persist fixture identities/intent BEFORE dispatch.
            try{await operation();}
            catch(Exception error)
            {
                var reason=error is InvalidOperationException?error.Data[ContractDiagnosticKey] as string:null;
                r.Failed.Add(name+": "+(reason??error.GetType().Name));await checkpoint(r);throw;
            }
            r.Passed.Add(name);await checkpoint(r);
        }
        try
        {
            await Step("activate",async()=> { var x=sync?p.ActivateProvider():await p.ActivateProviderAsync();Require(!x.IsError&&x.Result,"activation: "+x.Message); });
            await Step("avatar-save",async()=>Saved(sync?p.SaveAvatar(avatar):await p.SaveAvatarAsync(avatar),1));
            await Step("avatar-id",async()=>Require(Loaded(sync?p.LoadAvatar(r.OwnerId):await p.LoadAvatarAsync(r.OwnerId)).Id==r.OwnerId,"avatar ID"));
            await Step("avatar-username",async()=>Require(Loaded(sync?p.LoadAvatarByUsername(marker):await p.LoadAvatarByUsernameAsync(marker)).Id==r.OwnerId,"avatar username"));
            await Step("avatar-email",async()=>Require(Loaded(sync?p.LoadAvatarByEmail(avatar.Email):await p.LoadAvatarByEmailAsync(avatar.Email)).Id==r.OwnerId,"avatar email"));
            await Step("detail-save",async()=>Saved(sync?p.SaveAvatarDetail(detail):await p.SaveAvatarDetailAsync(detail),1));
            await Step("detail-id",async()=>Detail(Loaded(sync?p.LoadAvatarDetail(r.OwnerId):await p.LoadAvatarDetailAsync(r.OwnerId)),r.OwnerId));
            await Step("detail-username",async()=>Detail(Loaded(sync?p.LoadAvatarDetailByUsername(marker):await p.LoadAvatarDetailByUsernameAsync(marker)),r.OwnerId));
            await Step("detail-email",async()=>Detail(Loaded(sync?p.LoadAvatarDetailByEmail(avatar.Email):await p.LoadAvatarDetailByEmailAsync(avatar.Email)),r.OwnerId));
            await Step("graph-save",async()=>Saved(sync?p.SaveHolon(root,continueOnError:false):await p.SaveHolonAsync(root,continueOnError:false),2));
            await Step("holon-id",async()=>Require(Loaded(sync?p.LoadHolon(r.RootId,loadChildren:false):await p.LoadHolonAsync(r.RootId,loadChildren:false)).Name==marker,"holon payload"));
            root.Name=marker+"-updated";
            await Step("holon-update",async()=>Saved(sync?p.SaveHolon(root,saveChildren:false):await p.SaveHolonAsync(root,saveChildren:false),1));
            await Step("holon-update-read",async()=>Require(Loaded(sync?p.LoadHolon(r.RootId,loadChildren:false):await p.LoadHolonAsync(r.RootId,loadChildren:false)).Name==root.Name,"updated payload"));
            await Step("parent-query",async()=> {
                var x=sync?p.LoadHolonsForParent(r.RootId,loadChildren:false):await p.LoadHolonsForParentAsync(r.RootId,loadChildren:false);
                var rows=Collection(x);Require(rows.Count==1&&rows[0].Id==r.ChildId,"parent selection"); });
            await Step("metadata-query",async()=> {
                var x=sync?p.LoadHolonsByMetaData("conformance",marker,loadChildren:false):await p.LoadHolonsByMetaDataAsync("conformance",marker,loadChildren:false);
                var rows=Collection(x);Require(rows.Count==1&&rows[0].Id==r.RootId,"metadata selection"); });
            var batch=r.BatchIds.Select(id=>(IHolon)new Holon { Id=id,Name=marker+"-batch",CreatedByAvatarId=r.OwnerId,MetaData=null }).ToArray();
            await Step("batch-save-null-metadata",async()=>Saved(sync?p.SaveHolons(batch,saveChildren:false,continueOnError:false):await p.SaveHolonsAsync(batch,saveChildren:false,continueOnError:false),2));
            await Step("import",async()=> { var rows=new IHolon[] { new Holon { Id=r.ImportId,Name=marker+"-import",CreatedByAvatarId=r.OwnerId } };
                var x=sync?p.Import(rows):await p.ImportAsync(rows);Require(!x.IsError&&x.Result&&x.IsSaved,"import acknowledgement"); });
            await Step("owner-export",async()=> {
                var x=sync?p.ExportAllDataForAvatarById(r.OwnerId):await p.ExportAllDataForAvatarByIdAsync(r.OwnerId);
                var rows=Collection(x);var expected=new[]{r.RootId,r.ChildId,r.ImportId}.Concat(r.BatchIds).ToHashSet();
                Require(rows.Count==expected.Count&&rows.All(h=>h.CreatedByAvatarId==r.OwnerId)&&expected.SetEquals(rows.Select(h=>h.Id)),"owned export"); });
            // Every remaining storage operation. A failure is recorded and the run continues, so one run reports each operation.
            await RemainingOperationsAsync(p,r,sync,marker,checkpoint);
            // Healthy success path cleans only these exact owned identities. On failure preserve fixtures and stop.
            foreach(var id in new[]{r.ChildId,r.RootId,r.ImportId}.Concat(r.BatchIds))
                await Step("holon-delete-"+id.ToString("N"),async()=> {
                    var x=sync?p.DeleteHolon(id):await p.DeleteHolonAsync(id);
                    Require(!x.IsError&&x.IsDeleted&&x.DeletedCount==1,"delete acknowledgement/count");
                    var observed=sync?p.LoadHolon(id,loadChildren:false):await p.LoadHolonAsync(id,loadChildren:false);
                    var expectedName=id==r.RootId?marker+"-updated":id==r.ChildId?marker+"-child":id==r.ImportId?marker+"-import":marker+"-batch";
                    if(observed.Result==null){Absent(observed);r.DeletionKinds[id]="absent";}
                    else{
                        var tombstone=Loaded(observed);
                        Require(tombstone.Id==id&&tombstone.CreatedByAvatarId==r.OwnerId&&tombstone.Name==expectedName&&tombstone.IsDeleted&&tombstone.DeletedDate!=DateTime.MinValue,"owned deletion tombstone");
                        r.DeletionKinds[id]="soft";
                    }
                    // Raw storage collections may retain tombstones; none may expose this ID as live.
                    var rows=Collection(sync?p.LoadAllHolons(loadChildren:false):await p.LoadAllHolonsAsync(loadChildren:false));
                    var tombstones=rows.Where(h=>h.Id==id).ToList();
                    Require(tombstones.Count<=1&&tombstones.All(h=>h.IsDeleted&&h.DeletedDate!=DateTime.MinValue&&h.CreatedByAvatarId==r.OwnerId&&h.Name==expectedName),"no live or corrupted deleted record in raw collection");
                    var needsCleanup=observed.Result!=null||tombstones.Count!=0;
                    if(!needsCleanup && observeNativeTombstone!=null)
                        needsCleanup=await observeNativeTombstone(id,r.OwnerId,expectedName);
                    r.DeletionKinds[id]=needsCleanup?"soft":"absent";
                    Require(expectedDefaultDeletion==null||r.DeletionKinds[id]==expectedDefaultDeletion,"declared shipping default deletion contract");
                    if(id==r.ChildId){var children=Collection(sync?p.LoadHolonsForParent(r.RootId,loadChildren:false):await p.LoadHolonsForParentAsync(r.RootId,loadChildren:false));Require(children.All(h=>h.Id!=id),"deleted child excluded from parent membership");}
                    if(needsCleanup){
                        // Fixture maintenance AFTER testing the shipping default; never substitutes a hard delete for the API under test.
                        r.CurrentCase="fixture-hard-cleanup-"+id.ToString("N");await checkpoint(r);
                        Require(cleanupSoftDeletedFixture!=null,"explicit exact-fixture hard cleanup required");
                        var cleaned=await cleanupSoftDeletedFixture(id,sync);
                        Require(!cleaned.IsError&&cleaned.Result&&cleaned.IsDeleted,"fixture cleanup acknowledgement");
                        var absent=sync?p.LoadHolon(id,loadChildren:false):await p.LoadHolonAsync(id,loadChildren:false);
                        Absent(absent);
                        var remaining=Collection(sync?p.LoadAllHolons(loadChildren:false):await p.LoadAllHolonsAsync(loadChildren:false));
                        Require(remaining.All(h=>h.Id!=id),"independent fixture raw-collection absence");
                        r.HardCleanedFixtures.Add(id);
                    }
                });
            await Step("avatar-delete",async()=> { var x=sync?p.DeleteAvatar(r.OwnerId,softDelete:false):await p.DeleteAvatarAsync(r.OwnerId,softDelete:false);Require(!x.IsError&&x.Result&&x.IsDeleted,"avatar delete"); });
            await Step("avatar-detail-absence",async()=> {var a=sync?p.LoadAvatar(r.OwnerId):await p.LoadAvatarAsync(r.OwnerId);var d=sync?p.LoadAvatarDetail(r.OwnerId):await p.LoadAvatarDetailAsync(r.OwnerId);Absent(a);Absent(d);
                // Sign-up treats a name as free only on this answer; anything else stops it.
                var nobody="nobody-"+Guid.NewGuid().ToString("N");
                Absent(sync?p.LoadAvatarByUsername(nobody):await p.LoadAvatarByUsernameAsync(nobody));
                Absent(sync?p.LoadAvatarByEmail(nobody+"@example.invalid"):await p.LoadAvatarByEmailAsync(nobody+"@example.invalid")); });
            await Step("deactivate",async()=> {var x=sync?p.DeActivateProvider():await p.DeActivateProviderAsync();Require(!x.IsError&&x.Result,"deactivation"); });
            r.FixtureCleanupComplete=true;r.CurrentCase="complete";r.Succeeded=r.Failed.Count==0;
            if(!r.Succeeded){r.FailureType="ConformanceOperationFailures";r.FailureContract=string.Join("; ",r.Failed);}
            await checkpoint(r);
        }
        catch(Exception error)
        {
            // No fabricated success, retries, raw-prefix sweeps or error-message/credential dumping.
            r.FailureType=error.GetType().FullName??error.GetType().Name; // The suite's own reason is in FailureContract.
            if(error.GetType()==typeof(InvalidOperationException))
                r.FailureContract=error.Data[ContractDiagnosticKey] as string ?? "";
            await checkpoint(r);
        }
        return r;
    }
    /// <summary>A karma award writes the awarded avatar's karma and leaderboard records and one shared leaderboard per
    /// season, and they stay. This requires the live holons left after a run to be exactly those, then removes them, so the
    /// caller can go on to require that nothing at all remains in storage.</summary>
    public static async Task RemoveAwardRecordsAsync(IOASISStorageProvider p,Guid ownerId,Func<Guid,Task> hardDelete)
    {
        var loaded=await p.LoadAllHolonsAsync(loadChildren:false);
        Require(loaded!=null&&!loaded.IsError&&loaded.Result!=null,"award record listing");
        var records=loaded.Result.ToList();
        var shared=$"settings_avatar_{Guid.Empty}_leaderboard:Karma:";
        var boards=records.Where(h=>h.Name.StartsWith(shared,StringComparison.Ordinal))
            .Select(h=>h.Name.Substring(shared.Length).Split(':')).ToList();
        // The seasons KarmaManager awards into; Special and Event boards are not karma boards.
        var seasons=new[] { SeasonType.Daily,SeasonType.Weekly,SeasonType.Monthly,SeasonType.Quarterly,SeasonType.Yearly }.Select(s=>s.ToString()).ToArray();
        Require(boards.All(x=>x.Length==2&&x[1].Length==8&&x[1].All(char.IsAsciiDigit))&&boards.Count==seasons.Length
            &&boards.Select(x=>x[0]).ToHashSet().SetEquals(seasons),"one shared karma leaderboard per season");
        var own=records.Where(h=>!h.Name.StartsWith(shared,StringComparison.Ordinal)).Select(h=>h.Name).OrderBy(x=>x,StringComparer.Ordinal);
        Require(own.SequenceEqual(new[] { $"settings_avatar_{ownerId}_karma",$"settings_avatar_{ownerId}_leaderboard" }),
            "only the award records remain");
        foreach(var record in records)await hardDelete(record.Id);
    }
    private static async Task RemainingOperationsAsync(IOASISStorageProvider p,Report r,bool sync,string marker,Func<Report,Task> checkpoint)
    {
        var email=marker+"@example.invalid";
        var owned=new[]{r.RootId,r.ChildId,r.ImportId}.Concat(r.BatchIds).ToHashSet();
        async Task Probe(string name,Func<Task> operation,bool counted=true)
        {
            r.CurrentCase=name;await checkpoint(r);
            try{await operation();if(counted)r.Passed.Add(name);}
            catch(Exception error)
            {
                var reason=error is InvalidOperationException?error.Data[ContractDiagnosticKey] as string:null;
                r.Failed.Add(name+": "+(reason??error.GetType().Name+Where(error)));
            }
            await checkpoint(r);
        }
        async Task<IAvatar> FreshAvatar()=>Loaded(sync?p.LoadAvatar(r.OwnerId):await p.LoadAvatarAsync(r.OwnerId));
        async Task<IAvatarDetail> FreshDetail()=>Loaded(sync?p.LoadAvatarDetail(r.OwnerId):await p.LoadAvatarDetailAsync(r.OwnerId));
        void Owner(OASISResult<IAvatar> x){var a=Loaded(x);Require(a.Id==r.OwnerId&&a.Username==marker&&a.Email==email,"avatar selection");}
        void OwnedExport(OASISResult<IEnumerable<IHolon>> x)
        {
            var rows=Collection(x);
            Require(rows.Count==owned.Count&&rows.All(h=>h.CreatedByAvatarId==r.OwnerId)&&owned.SetEquals(rows.Select(h=>h.Id)),"owned export");
        }

        await Probe("LoadAllAvatars",async()=> {
            var x=sync?p.LoadAllAvatars():await p.LoadAllAvatarsAsync();
            Require(x!=null&&!x.IsError&&x.Result!=null,"collection acknowledgement");
            var mine=x.Result.Where(a=>a.Id==r.OwnerId).ToList();Require(mine.Count==1&&mine[0].Username==marker,"saved avatar listed once"); });
        await Probe("LoadAllAvatarDetails",async()=> {
            var x=sync?p.LoadAllAvatarDetails():await p.LoadAllAvatarDetailsAsync();
            Require(x!=null&&!x.IsError&&x.Result!=null,"collection acknowledgement");
            var mine=x.Result.Where(d=>d.Id==r.OwnerId).ToList();Require(mine.Count==1,"saved detail listed once");Detail(mine[0],r.OwnerId); });
        await Probe("LoadAvatarByProviderKey",async()=> {
            var saved=await FreshAvatar();
            var key=saved.ProviderUniqueStorageKey!=null&&saved.ProviderUniqueStorageKey.TryGetValue(p.ProviderType.Value,out var stored)&&!string.IsNullOrWhiteSpace(stored)?stored:r.OwnerId.ToString();
            Owner(sync?p.LoadAvatarByProviderKey(key):await p.LoadAvatarByProviderKeyAsync(key)); });

        var verification=marker+"-verification";var reset=marker+"-reset";var refresh=marker+"-refresh";
        await Probe("token-fixture-save",async()=> {
            var a=await FreshAvatar();a.VerificationToken=verification;a.ResetToken=reset;a.RefreshToken=refresh;a.RefreshTokens=new List<RefreshToken> { new RefreshToken { Token=refresh } };
            Saved(sync?p.SaveAvatar(a):await p.SaveAvatarAsync(a),1); },counted:false);
        await Probe("LoadAvatarByVerificationToken",async()=>Owner(sync?p.LoadAvatarByVerificationToken(verification):await p.LoadAvatarByVerificationTokenAsync(verification)));
        await Probe("LoadAvatarByResetToken",async()=>Owner(sync?p.LoadAvatarByResetToken(reset):await p.LoadAvatarByResetTokenAsync(reset)));
        await Probe("LoadAvatarByRefreshToken",async()=>Owner(sync?p.LoadAvatarByRefreshToken(refresh):await p.LoadAvatarByRefreshTokenAsync(refresh)));
        var publicKey=marker+"-public";var privateKey=marker+"-private"; // Generated test strings, not key material.
        await Probe("wallet-fixture-save",async()=> {
            var a=await FreshAvatar();
            a.ProviderWallets??=new Dictionary<ProviderType,List<IProviderWallet>>();
            a.ProviderWallets[p.ProviderType.Value]=new List<IProviderWallet> { new ProviderWallet { Id=Guid.NewGuid(),ProviderType=p.ProviderType.Value,PublicKey=publicKey,PrivateKey=privateKey } };
            Saved(sync?p.SaveAvatar(a):await p.SaveAvatarAsync(a),1); },counted:false);
        await Probe("LoadAvatarByPublicKey",async()=>Owner(sync?p.LoadAvatarByPublicKey(publicKey):await p.LoadAvatarByPublicKeyAsync(publicKey)));
        await Probe("LoadAvatarByPrivateKey",async()=>Owner(sync?p.LoadAvatarByPrivateKey(privateKey):await p.LoadAvatarByPrivateKeyAsync(privateKey)));

        await Probe("ExportAllDataForAvatarByUsername",async()=>OwnedExport(sync?p.ExportAllDataForAvatarByUsername(marker):await p.ExportAllDataForAvatarByUsernameAsync(marker)));
        await Probe("ExportAllDataForAvatarByEmail",async()=>OwnedExport(sync?p.ExportAllDataForAvatarByEmail(email):await p.ExportAllDataForAvatarByEmailAsync(email)));
        await Probe("ExportAll",async()=> {
            var rows=Collection(sync?p.ExportAll():await p.ExportAllAsync());
            Require(owned.IsSubsetOf(rows.Select(h=>h.Id)),"every saved holon exported"); });
        await Probe("Search",async()=> {
            var query=new SearchParams { SearchOnlyForCurrentAvatar=false,SearchGroups=new List<ISearchGroupBase> {
                new SearchTextGroup { SearchQuery=marker,SearchHolons=true,HolonType=HolonType.All } } };
            var x=sync?p.Search(query,loadChildren:false):await p.SearchAsync(query,loadChildren:false);
            Require(x!=null&&!x.IsError&&x.Result?.SearchResultHolons!=null,"search acknowledgement");
            var ids=x.Result.SearchResultHolons.Select(h=>h.Id).ToHashSet();
            Require(ids.SetEquals(owned),"search returns exactly the matching holons"); });

        // Karma goes through KarmaManager, which works on the current storage provider.
        // Every provider says "not found" the same way, or the managers treat the answer as inconclusive.
        await Probe("MissingAvatar",async()=> { var id=Guid.NewGuid();NotFound(sync?p.LoadAvatar(id):await p.LoadAvatarAsync(id)); });
        await Probe("MissingAvatarDetail",async()=> { var id=Guid.NewGuid();NotFound(sync?p.LoadAvatarDetail(id):await p.LoadAvatarDetailAsync(id)); });
        await Probe("MissingHolon",async()=> { var id=Guid.NewGuid();NotFound(sync?p.LoadHolon(id):await p.LoadHolonAsync(id)); });

        await Probe("karma-provider-selection",async()=> {
            // KarmaManager's managers need a loaded DNA; a test host has none, so supply defaults.
            ProviderManager.Instance.OASISDNA??=new NextGenSoftware.OASIS.API.DNA.OASISDNA { OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS() };
            // A load times each store out by this section; DNA read from a file always has it.
            ProviderManager.Instance.OASISDNA.OASIS.StorageProviders??=new NextGenSoftware.OASIS.API.DNA.StorageProviderSettings();
            ProviderManager.Instance.UnRegisterProvider(p.ProviderType.Value);
            ProviderManager.Instance.RegisterProvider(p);
            var selected=ProviderManager.Instance.SetAndActivateCurrentStorageProvider(p);
            Require(!selected.IsError&&ReferenceEquals(ProviderManager.Instance.CurrentStorageProvider,p),"current storage provider");
            // Karma state is read through HyperDrive, which answers from the failover list.
            ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders(new[]{p.ProviderType});
            await Task.CompletedTask; },counted:false);
        await Probe("AddKarmaToAvatar",async()=> {
            var detail=await FreshDetail();
            var x=sync?p.AddKarmaToAvatar(detail,KarmaTypePositive.BeAHero,KarmaSourceType.IPhoneApp,marker,marker):await p.AddKarmaToAvatarAsync(detail,KarmaTypePositive.BeAHero,KarmaSourceType.IPhoneApp,marker,marker);
            Acknowledged(x,"karma acknowledgement");
            // The points for a type are KarmaManager's alone; no number is passed here.
            Require((await FreshDetail()).Karma==x.Result.TotalKarma&&x.Result.TotalKarma==NextGenSoftware.OASIS.API.Core.Managers.KarmaManager.GetKarmaForType(KarmaTypePositive.BeAHero),"stored karma after add"); });
        await Probe("RemoveKarmaFromAvatar",async()=> {
            var detail=await FreshDetail();var before=detail.Karma;
            var x=sync?p.RemoveKarmaFromAvatar(detail,KarmaTypeNegative.BeingSelfish,KarmaSourceType.IPhoneApp,marker,marker):await p.RemoveKarmaFromAvatarAsync(detail,KarmaTypeNegative.BeingSelfish,KarmaSourceType.IPhoneApp,marker,marker);
            Acknowledged(x,"karma acknowledgement");
            var after=(await FreshDetail()).Karma;Require(after==x.Result.TotalKarma&&after==before-NextGenSoftware.OASIS.API.Core.Managers.KarmaManager.GetKarmaForType(KarmaTypeNegative.BeingSelfish),"stored karma after remove"); });

        var extraNames=r.ExtraIds.Select((_,i)=>marker+"-extra"+i).ToArray();
        for(var i=0;i<r.ExtraIds.Length;i++)
        {
            var id=r.ExtraIds[i];var name=extraNames[i];
            await Probe("extra-fixture-save-"+i,async()=> {
                Saved(sync?p.SaveAvatar(new Avatar { Id=id,Username=name,Email=name+"@example.invalid",FirstName=name,IsActive=true }):await p.SaveAvatarAsync(new Avatar { Id=id,Username=name,Email=name+"@example.invalid",FirstName=name,IsActive=true }),1);
                var detail=new AvatarDetail { Id=id,Username=name,Email=name+"@example.invalid",Karma=1 };
                Saved(sync?p.SaveAvatarDetail(detail):await p.SaveAvatarDetailAsync(detail),1); },counted:false);
        }
        async Task AvatarDeleted(int i,Func<string,Task<OASISResult<bool>>> delete,string selector)
        {
            var before=Loaded(sync?p.LoadAvatar(r.ExtraIds[i]):await p.LoadAvatarAsync(r.ExtraIds[i]));Require(before.Id==r.ExtraIds[i],"fixture present before delete");
            var x=await delete(selector);Require(x!=null&&!x.IsError&&x.Result,"delete acknowledgement");
            var after=sync?p.LoadAvatar(r.ExtraIds[i]):await p.LoadAvatarAsync(r.ExtraIds[i]);
            Require(!after.IsError&&after.Result!=null&&after.Result.DeletedDate!=DateTime.MinValue,"deleted avatar is returned with its deleted mark");
        }
        async Task DetailDeleted(int i,Func<Task<OASISResult<bool>>> delete)
        {
            var before=Loaded(sync?p.LoadAvatarDetail(r.ExtraIds[i]):await p.LoadAvatarDetailAsync(r.ExtraIds[i]));Require(before.Id==r.ExtraIds[i],"fixture present before delete");
            var x=await delete();Require(x!=null&&!x.IsError&&x.Result,"delete acknowledgement");
            var after=sync?p.LoadAvatarDetail(r.ExtraIds[i]):await p.LoadAvatarDetailAsync(r.ExtraIds[i]);
            Require(!after.IsError&&after.Result!=null&&after.Result.DeletedDate!=DateTime.MinValue,"deleted detail is returned with its deleted mark");
        }
        await Probe("DeleteAvatarByUsername",()=>AvatarDeleted(0,async s=>sync?p.DeleteAvatarByUsername(s):await p.DeleteAvatarByUsernameAsync(s),extraNames[0]));
        await Probe("DeleteAvatarByEmail",()=>AvatarDeleted(1,async s=>sync?p.DeleteAvatarByEmail(s):await p.DeleteAvatarByEmailAsync(s),extraNames[1]+"@example.invalid"));
        await Probe("DeleteAvatarDetail",()=>DetailDeleted(2,async()=>sync?p.DeleteAvatarDetail(r.ExtraIds[2]):await p.DeleteAvatarDetailAsync(r.ExtraIds[2])));
        await Probe("DeleteAvatarDetailByEmail",()=>DetailDeleted(3,async()=>sync?p.DeleteAvatarDetailByEmail(extraNames[3]+"@example.invalid"):await p.DeleteAvatarDetailByEmailAsync(extraNames[3]+"@example.invalid")));
        await Probe("DeleteAvatarDetailByUsername",()=>DetailDeleted(4,async()=>sync?p.DeleteAvatarDetailByUsername(extraNames[4]):await p.DeleteAvatarDetailByUsernameAsync(extraNames[4])));
        // Deleting an account finishes whatever state its detail is in. ExtraIds 2 and 3 had only their detail deleted above.
        await Probe("DeleteAvatar-detail-already-deleted",()=>AvatarDeleted(2,async _=>sync?p.DeleteAvatar(r.ExtraIds[2]):await p.DeleteAvatarAsync(r.ExtraIds[2]),extraNames[2]));
        await Probe("DeleteAvatar-detail-missing",async()=> {
            // Where a provider cannot hard delete a detail, this repeats the already deleted case.
            var gone=sync?p.DeleteAvatarDetail(r.ExtraIds[3],softDelete:false):await p.DeleteAvatarDetailAsync(r.ExtraIds[3],softDelete:false);
            Require(gone!=null&&(!gone.IsError||gone.ErrorCode=="AVATAR_DETAIL_HARD_DELETE_NOT_SUPPORTED"),"detail removal");
            await AvatarDeleted(3,async _=>sync?p.DeleteAvatar(r.ExtraIds[3]):await p.DeleteAvatarAsync(r.ExtraIds[3]),extraNames[3]); });
        foreach(var id in r.ExtraIds)
            await Probe("extra-fixture-cleanup-"+id.ToString("N"),async()=> {
                var d=sync?p.DeleteAvatarDetail(id,softDelete:false):await p.DeleteAvatarDetailAsync(id,softDelete:false);// Providers without detail hard delete say so; the backend is disposable.
                Require(d!=null&&(!d.IsError||d.ErrorCode=="AVATAR_DETAIL_HARD_DELETE_NOT_SUPPORTED"||d.ErrorCode==OASISResultErrorCodes.RecordNotFound),"detail fixture cleanup");
                var x=sync?p.DeleteAvatar(id,softDelete:false):await p.DeleteAvatarAsync(id,softDelete:false);Require(x!=null&&!x.IsError,"fixture cleanup"); },counted:false);
    }
    // Argument errors name only a parameter and a method, never stored data.
    private static string Where(Exception error)=>error is not ArgumentException argument?"":
        $" ({argument.ParamName} at {string.Join(" < ",(error.StackTrace??"").Split('\n').Take(4).Select(x=>x.Trim().Split('(')[0]))})";
    // IsError may be either way (Core accepts both); the code is required and no exception is allowed.
    private static void NotFound<T>(OASISResult<T> x) where T:class=>Require(x!=null&&x.Result==null&&x.ErrorCode==OASISResultErrorCodes.RecordNotFound&&x.Exception==null,"missing record carries the RecordNotFound code");
    private static void Absent<T>(OASISResult<T> x) where T:class=>Require(x.Result==null&&!x.IsLoaded&&x.LoadedCount==0&&(!x.IsError||x.ErrorCode==OASISResultErrorCodes.RecordNotFound),"independent absence; transport failure is not proof");
    private static void Require(bool value,string contract)
    {
        if(value)return;
        var error=new InvalidOperationException("Storage conformance failed: "+contract);
        error.Data[ContractDiagnosticKey]=contract;
        throw error;
    }
    // The provider's own message can carry connection details, so it is reported only where a workflow opts in
    // because every backend and credential in the job is disposable.
    private static void Saved<T>(OASISResult<T> x,int count)
    {
        var saved=x!=null&&!x.IsError&&x.IsSaved&&x.SavedCount==count;
        var contract="save acknowledgement/count";
        if(!saved&&System.Environment.GetEnvironmentVariable("OASIS_CONFORMANCE_DIAGNOSTICS")=="1")
            contract+=$" (error={x?.IsError}, saved={x?.IsSaved}, count={x?.SavedCount}: {x?.Message})";
        Require(saved,contract);
    }
    private static void Acknowledged<T>(OASISResult<T> x,string contract) where T:class
    {
        var ok=x!=null&&!x.IsError&&x.Result!=null;
        if(!ok&&System.Environment.GetEnvironmentVariable("OASIS_CONFORMANCE_DIAGNOSTICS")=="1")contract+=$" (error={x?.IsError}: {x?.Message})";
        Require(ok,contract);
    }
    private static T Loaded<T>(OASISResult<T> x) where T:class {Require(x!=null&&!x.IsError&&x.IsLoaded&&x.LoadedCount==1&&x.Result!=null,"single read acknowledgement/count");return x.Result;}
    private static List<IHolon> Collection(OASISResult<IEnumerable<IHolon>> x) {Require(x!=null&&!x.IsError&&x.IsLoaded&&x.Result!=null,"collection acknowledgement");var rows=x.Result.ToList();Require(x.LoadedCount==rows.Count,"collection count");return rows;}
    private static void Detail(IAvatarDetail d,Guid id)=>Require(d.Id==id&&d.Karma==17&&d.XP==31,"avatar detail payload");
}
