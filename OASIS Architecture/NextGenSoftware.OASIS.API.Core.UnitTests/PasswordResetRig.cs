using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// The real AvatarManager (Legacy routing) over a provider double that really stores avatars (as copies) and finds them by
/// id, email, username or the exact stored reset token, answering a miss the way the Mongo repository does (no avatar,
/// RecordNotFound, no error). The emailed reset link is captured, so a test reads the token the account holder would get.
/// </summary>
internal sealed class PasswordResetRig
{
    public const string Email = "holder@example.invalid";
    public const string Password = "fixture-password-1";
    public const string InvalidTokenMessage = "The password reset token is invalid or has expired.";
    public const string UnapprovedReturnUrlMessage = "The password reset return URL is not an approved OASIS address.";
    public const string DefaultSite = "https://portal.example.org";

    private readonly Dictionary<Guid, IAvatar> _store = new();
    private readonly List<(string To, string Html)> _mails = new();
    private readonly List<Task> _work = new();
    private int _emailLookups;

    public Guid AvatarId { get; } = Guid.NewGuid();
    public AvatarManager Manager { get; }
    public OASISDNA DNA { get; }
    public ProviderManager Routing { get; }
    public IOASISStorageProvider Provider { get; }

    /// <summary>While set, every email lookup waits for it (the account work cannot finish before it is released).</summary>
    public TaskCompletionSource<bool>? EmailLookupGate { get; set; }

    /// <summary>While set, forgot-password account work is started only once it is released.</summary>
    public TaskCompletionSource<bool>? WorkStartGate { get; set; }

    /// <summary>When set, the email lookup fails with this provider message.</summary>
    public string? EmailLookupFailure { get; set; }

    /// <summary>When set, the reset-token lookup fails with this provider message.</summary>
    public string? ResetLookupFailure { get; set; }

    /// <summary>How a lookup that finds nothing is answered: the Mongo answer by default.</summary>
    public Func<OASISResult<IAvatar>> MissAnswer { get; set; } = () => new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound };

    /// <summary>The number of email lookups the provider has answered or is answering.</summary>
    public int EmailLookups => Volatile.Read(ref _emailLookups);

    /// <summary>Completes when the next reset email is sent.</summary>
    public TaskCompletionSource<bool> MailSent { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="configureEmail">Changes the DNA email settings (the reset return list) before the manager starts.</param>
    /// <param name="runWorkInline">True to run the forgot-password account work inline and let <see cref="SettleAsync"/>
    /// await it; false keeps the manager's own background runner.</param>
    /// <param name="configureDna">Changes the whole DNA (for example removes the Email section) before the manager starts.</param>
    /// <param name="storeAccount">False for a provider that holds no account.</param>
    public PasswordResetRig(Action<EmailSettings>? configureEmail = null, bool runWorkInline = true, Action<OASISDNA>? configureDna = null,
        bool storeAccount = true)
    {
        DNA = new OASISDNA();
        DNA.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        DNA.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        DNA.OASIS.Security = new SecuritySettings
        {
            SecretKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N"),
            AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true }
        };
        DNA.OASIS.Email = new EmailSettings { DisableAllEmails = true, OASISWebSiteURL = DefaultSite };
        configureEmail?.Invoke(DNA.OASIS.Email);
        configureDna?.Invoke(DNA);

        if (storeAccount)
            _store[AvatarId] = new Avatar
            {
                Id = AvatarId, Email = Email, Username = "holder", FirstName = "Hol", LastName = "Der", IsActive = true,
                CreatedDate = DateTime.UtcNow.AddDays(-30), VersionId = Guid.NewGuid(), Version = 1,
                Verified = DateTime.UtcNow.AddDays(-1), AvatarType = new EnumValue<AvatarType>(AvatarType.User),
                Password = PasswordEncryptionHelper.HashPassword(Password, DNA.OASIS.Security.AvatarPassword),
                RefreshTokens = new() { new RefreshToken { Token = "earlier-session", Created = DateTime.UtcNow.AddHours(-1), Expires = DateTime.UtcNow.AddDays(1) } },
                MetaData = new Dictionary<string, object>()
            };

        Provider = CreateProvider(ProviderType.MongoDBOASIS, this);

        Routing = new ProviderManager(null, DNA) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(Routing.RegisterProvider(Provider));
        Assert.False(Routing.SetAndActivateCurrentStorageProvider(Provider).IsError);
        if (DNA.OASIS.Email != null)
            EmailManager.Initialize(DNA);

        Manager = new AvatarManager(Provider, DNA, Routing);
        Manager.SendPasswordResetMail = (to, subject, html) =>
        {
            TaskCompletionSource<bool> sent;
            lock (_mails)
            {
                _mails.Add((to, html));
                sent = MailSent;
                MailSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            sent.TrySetResult(true);
            return Task.CompletedTask;
        };

        if (runWorkInline)
            Manager.RunPasswordResetWork = work =>
            {
                TaskCompletionSource<bool>? gate = WorkStartGate;
                Task task = gate == null ? work() : StartAfter(gate.Task, work);
                lock (_work) _work.Add(task);
                return task;
            };
    }

    /// <summary>Another provider double over the store of <paramref name="holder"/>, registered with this rig's routing.</summary>
    public IOASISStorageProvider AddProvider(ProviderType type, PasswordResetRig holder)
    {
        IOASISStorageProvider provider = CreateProvider(type, holder);
        Assert.True(Routing.RegisterProvider(provider));
        return provider;
    }

    private static async Task StartAfter(Task gate, Func<Task> work)
    {
        await gate;
        await work();
    }

    private static IOASISStorageProvider CreateProvider(ProviderType type, PasswordResetRig rig)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(type));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture-" + type);
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns((string email, int _) =>
        {
            Interlocked.Increment(ref rig._emailLookups);
            rig.EmailLookupGate?.Task.Wait();
            return rig.FindByEmail(email);
        });
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).Returns(async (string email, int _) =>
        {
            Interlocked.Increment(ref rig._emailLookups);
            if (rig.EmailLookupGate != null)
                await rig.EmailLookupGate.Task;
            return rig.FindByEmail(email);
        });
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int _) => rig.Find(a => a.Id == id));
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int _) => rig.Find(a => a.Id == id));
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns((string name, int _) => rig.Find(a => a.Username == name));
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string name, int _) => rig.Find(a => a.Username == name));
        provider.Setup(p => p.LoadAvatarByResetToken(It.IsAny<string>(), It.IsAny<int>())).Returns((string token, int _) => rig.FindByResetToken(token));
        provider.Setup(p => p.LoadAvatarByResetTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string token, int _) => rig.FindByResetToken(token));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => rig.Save(avatar));
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => rig.Save(avatar));
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });
        provider.Setup(p => p.DeleteAvatar(It.IsAny<Guid>(), It.IsAny<bool>())).Returns((Guid id, bool _) => rig.MarkDeleted(a => a.Id == id));
        provider.Setup(p => p.DeleteAvatarAsync(It.IsAny<Guid>(), It.IsAny<bool>())).ReturnsAsync((Guid id, bool _) => rig.MarkDeleted(a => a.Id == id));
        provider.Setup(p => p.DeleteAvatarByUsername(It.IsAny<string>(), It.IsAny<bool>())).Returns((string name, bool _) => rig.MarkDeleted(a => a.Username == name));
        provider.Setup(p => p.DeleteAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync((string name, bool _) => rig.MarkDeleted(a => a.Username == name));
        return provider.Object;
    }

    private OASISResult<bool> MarkDeleted(Func<IAvatar, bool> predicate)
    {
        lock (_store)
        {
            var matches = _store.Values.Where(predicate).ToList();
            matches.ForEach(a => a.DeletedDate = DateTime.UtcNow);
            return new OASISResult<bool>(matches.Count > 0) { IsSaved = matches.Count > 0 };
        }
    }

    /// <summary>A copy of the stored avatar.</summary>
    public IAvatar Stored
    {
        get { lock (_store) return AvatarAuthResponse.DetachForProfile(_store[AvatarId]); }
    }

    /// <summary>A copy of the stored avatar with this id, or null.</summary>
    public IAvatar? StoredById(Guid id)
    {
        lock (_store) return _store.TryGetValue(id, out IAvatar? avatar) ? AvatarAuthResponse.DetachForProfile(avatar) : null;
    }

    /// <summary>Changes the stored avatar directly, as if time had passed or another node had written it.</summary>
    public void Edit(Action<IAvatar> change)
    {
        lock (_store) change(_store[AvatarId]);
    }

    /// <summary>Replaces the stored avatar with a changed copy of itself, as another request saving the account would: a copy that
    /// was loaded earlier no longer shares the stored object.</summary>
    public void SaveFromAnotherRequest(Action<IAvatar> change)
    {
        lock (_store)
        {
            IAvatar copy = AvatarAuthResponse.DetachForProfile(_store[AvatarId]);
            change(copy);
            _store[AvatarId] = copy;
        }
    }

    public IReadOnlyList<(string To, string Html)> Mails
    {
        get { lock (_mails) return _mails.ToList(); }
    }

    /// <summary>Waits for the forgot-password account work started so far.</summary>
    public async Task SettleAsync()
    {
        Task[] pending;
        lock (_work) pending = _work.ToArray();
        await Task.WhenAll(pending);
    }

    public async Task<OASISResult<string>> ForgotAsync(bool useAsync, string email = Email, string? returnUrl = null)
    {
        OASISResult<string> reply = useAsync
            ? await Manager.ForgotPasswordAsync(email, ProviderType.Default, returnUrl)
            : Manager.ForgotPassword(email, ProviderType.Default, returnUrl);
        await SettleAsync();
        return reply;
    }

    /// <summary>Asks for a reset and returns the token from the email it sent.</summary>
    public async Task<string> RequestTokenAsync(string? returnUrl = null, bool useAsync = true)
    {
        int before = Mails.Count;
        var reply = await ForgotAsync(useAsync, Email, returnUrl);
        Assert.False(reply.IsError, reply.Message);
        Assert.Equal(before + 1, Mails.Count);
        return TokenFrom(Mails[^1].Html);
    }

    public async Task<OASISResult<string>> ResetAsync(bool useAsync, string? token, string? oldPassword, string? newPassword)
        => useAsync ? await Manager.ResetPasswordAsync(token!, oldPassword!, newPassword!) : Manager.ResetPassword(token!, oldPassword!, newPassword!);

    public bool StoredPasswordIs(string password)
        => PasswordEncryptionHelper.VerifyPassword(password, Stored.Password, DNA.OASIS.Security.AvatarPassword);

    /// <summary>Every link in the email, HTML-decoded.</summary>
    public static List<string> LinksFrom(string html)
        => Regex.Matches(html, "href='([^']*)'").Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToList();

    public static string TokenFrom(string html)
    {
        string link = LinksFrom(html)[0];
        int start = link.IndexOf("?token=", StringComparison.Ordinal);
        Assert.True(start > 0, link);
        return Uri.UnescapeDataString(link.Substring(start + "?token=".Length));
    }

    public static string Sha256Hex(string value)
        => string.Concat(SHA256.HashData(Encoding.UTF8.GetBytes(value)).Select(b => b.ToString("x2")));

    /// <summary>Collects the server's error and warning log lines (OASISErrorHandling.OnError and OnWarning) until disposed.</summary>
    public static ErrorLog CaptureErrors() => new();

    internal sealed class ErrorLog : IDisposable
    {
        private readonly List<string> _lines = new();

        public ErrorLog()
        {
            OASISErrorHandling.OnError += Collect;
            OASISErrorHandling.OnWarning += CollectWarning;
        }

        public IReadOnlyList<string> Lines
        {
            get { lock (_lines) return _lines.ToList(); }
        }

        private void Collect(object? sender, OASISErrorEventArgs e)
        {
            lock (_lines) _lines.Add(e.Reason ?? "");
        }

        private void CollectWarning(object? sender, OASISWarningEventArgs e)
        {
            lock (_lines) _lines.Add(e.Reason ?? "");
        }

        public void Dispose()
        {
            OASISErrorHandling.OnError -= Collect;
            OASISErrorHandling.OnWarning -= CollectWarning;
        }
    }

    private OASISResult<IAvatar> FindByEmail(string email)
    {
        if (EmailLookupFailure != null)
            return new OASISResult<IAvatar> { IsError = true, Message = EmailLookupFailure };

        return Find(a => string.Equals(a.Email, email, StringComparison.OrdinalIgnoreCase));
    }

    private OASISResult<IAvatar> FindByResetToken(string token)
    {
        if (ResetLookupFailure != null)
            return new OASISResult<IAvatar> { IsError = true, Message = ResetLookupFailure };

        return Find(a => !string.IsNullOrEmpty(token) && string.Equals(a.ResetToken, token, StringComparison.Ordinal));
    }

    private OASISResult<IAvatar> Find(Func<IAvatar, bool> predicate)
    {
        lock (_store)
        {
            IAvatar? match = _store.Values.FirstOrDefault(predicate);
            return match == null
                ? MissAnswer()
                : new OASISResult<IAvatar>(AvatarAuthResponse.DetachForProfile(match)) { IsLoaded = true };
        }
    }

    /// <summary>How many saves the provider has stored, and how many it refused as stale.</summary>
    public int StoredSaves { get; private set; }
    public int RefusedSaves { get; private set; }

    /// <summary>Stores the avatar. Like Mongo, SQLite and Neo4j it refuses a save that declares a predecessor revision
    /// (PreviousVersionId) the stored account has moved past (AccountSaveRevision.RequireDeclaredSuccessor).</summary>
    private OASISResult<IAvatar> Save(IAvatar avatar)
    {
        lock (_store)
        {
            if (_store.TryGetValue(avatar.Id, out IAvatar? current) && avatar.PreviousVersionId != Guid.Empty && avatar.VersionId != current.VersionId &&
                (avatar.PreviousVersionId != current.VersionId || avatar.Version != current.Version + 1))
            {
                RefusedSaves++;
                return new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, ErrorCode = StorageLifecycleConflictException.ErrorCode,
                    Message = "The account changed after it was opened. Reload it before saving." };
            }

            _store[avatar.Id] = AvatarAuthResponse.DetachForProfile(avatar);
            StoredSaves++;
        }
        return new OASISResult<IAvatar>(avatar) { IsSaved = true };
    }
}
