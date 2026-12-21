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
/// The real AvatarManager over a provider double that really stores avatars (as copies) and finds them by id, email or the
/// exact stored reset token, the way the Mongo and SQLite lookups do. The emailed reset link is captured, so a test reads
/// the token the account holder would get.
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

    public Guid AvatarId { get; } = Guid.NewGuid();
    public AvatarManager Manager { get; }
    public OASISDNA DNA { get; }

    /// <summary>While set, every email lookup waits for it (the account work cannot finish before it is released).</summary>
    public TaskCompletionSource<bool>? EmailLookupGate { get; set; }

    /// <summary>When set, the email lookup fails with this provider message.</summary>
    public string? EmailLookupFailure { get; set; }

    /// <summary>When set, the reset-token lookup fails with this provider message.</summary>
    public string? ResetLookupFailure { get; set; }

    /// <summary>Completes when the next reset email is sent.</summary>
    public TaskCompletionSource<bool> MailSent { get; private set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="configureEmail">Changes the DNA email settings (the reset return list) before the manager starts.</param>
    /// <param name="runWorkInline">True to run the forgot-password account work inline and let <see cref="SettleAsync"/>
    /// await it; false keeps the manager's own background runner.</param>
    public PasswordResetRig(Action<EmailSettings>? configureEmail = null, bool runWorkInline = true)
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

        _store[AvatarId] = new Avatar
        {
            Id = AvatarId, Email = Email, Username = "holder", FirstName = "Hol", LastName = "Der", IsActive = true,
            Verified = DateTime.UtcNow.AddDays(-1), AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            Password = PasswordEncryptionHelper.HashPassword(Password, DNA.OASIS.Security.AvatarPassword),
            RefreshTokens = new() { new RefreshToken { Token = "earlier-session", Created = DateTime.UtcNow.AddHours(-1), Expires = DateTime.UtcNow.AddDays(1) } },
            MetaData = new Dictionary<string, object>()
        };

        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns((string email, int _) =>
        {
            EmailLookupGate?.Task.Wait();
            return FindByEmail(email);
        });
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).Returns(async (string email, int _) =>
        {
            if (EmailLookupGate != null)
                await EmailLookupGate.Task;
            return FindByEmail(email);
        });
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int _) => Find(a => a.Id == id));
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int _) => Find(a => a.Id == id));
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns((string name, int _) => Find(a => a.Username == name));
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string name, int _) => Find(a => a.Username == name));
        provider.Setup(p => p.LoadAvatarByResetToken(It.IsAny<string>(), It.IsAny<int>())).Returns((string token, int _) => FindByResetToken(token));
        provider.Setup(p => p.LoadAvatarByResetTokenAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string token, int _) => FindByResetToken(token));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail d) => new OASISResult<IAvatarDetail>(d) { IsSaved = true });

        var routing = new ProviderManager(null, DNA) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        EmailManager.Initialize(DNA);

        Manager = new AvatarManager(provider.Object, DNA, routing);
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
                Task task = work();
                lock (_work) _work.Add(task);
                return task;
            };
    }

    /// <summary>A copy of the stored avatar.</summary>
    public IAvatar Stored
    {
        get { lock (_store) return AvatarAuthResponse.DetachForProfile(_store[AvatarId]); }
    }

    /// <summary>Changes the stored avatar directly, as if time had passed or another node had written it.</summary>
    public void Edit(Action<IAvatar> change)
    {
        lock (_store) change(_store[AvatarId]);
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
                ? new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound }
                : new OASISResult<IAvatar>(AvatarAuthResponse.DetachForProfile(match)) { IsLoaded = true };
        }
    }

    private OASISResult<IAvatar> Save(IAvatar avatar)
    {
        lock (_store) _store[avatar.Id] = AvatarAuthResponse.DetachForProfile(avatar);
        return new OASISResult<IAvatar>(avatar) { IsSaved = true };
    }
}
