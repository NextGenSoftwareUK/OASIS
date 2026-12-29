using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TONOASIS;

/// <summary>Native local TVM storage with mandatory shared private records.
/// Public-network transport, NFT/wallet and HyperDrive parity are not implied.</summary>
public sealed partial class TONOASIS : KeyValueStorageProviderBase, IDisposable
{
    private readonly TonProviderBackend _owner;
    private bool _disposed;

    public TONOASIS() : base(new PublicQueryOnlyBackend())
    {
        ProviderName = "TONOASIS";
        ProviderDescription = "Native TON public header queries";
        ProviderType = new(Core.Enums.ProviderType.TONOASIS);
        ProviderCategory = new(Core.Enums.ProviderCategory.Storage);
    }

    public TONOASIS(TonSandboxStorageOptions options, Func<byte[]> encryptionKeyResolver)
        : this(new TonProviderBackend(PersistedPrivateKeyValueBackend.Create(
            new TonSandboxStorageBackend(options), encryptionKeyResolver))) { }

    private TONOASIS(TonProviderBackend owner) : base(owner)
    {
        _owner = owner;
        owner.IsActive = () => IsProviderActivated && !_disposed;
        ProviderName = "TONOASIS";
        ProviderDescription = "Native TON local TVM storage (explicit emulator source)";
        ProviderType = new(Core.Enums.ProviderType.TONOASIS);
        ProviderCategory = new(Core.Enums.ProviderCategory.Storage);
    }

    [Obsolete("Use explicit native TVM options and separately persisted storage encryption key.")]
    public TONOASIS(string hostUri, string chainPrivateKey, string contractAddress)
        : this(RejectEvmConfiguration(), () => throw new NotSupportedException()) { }

    private static TonSandboxStorageOptions RejectEvmConfiguration()
        => throw new NotSupportedException("EVM configuration cannot execute native TON. Supply explicit native TVM source options.");

    public override async Task<OASISResult<bool>> ActivateProviderAsync()
    {
        if (_owner == null)
            return new OASISResult<bool> { IsError = true, ErrorCount = 1, Result = false,
                ErrorCode = "TON_STORAGE_NOT_CONFIGURED", Message = "Explicit native TVM storage options are required." };

        await _owner.Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            await _owner.Private.VerifyAsync().ConfigureAwait(false);
            await EnsureSecondaryIndexesAsync().ConfigureAwait(false);
            IsProviderActivated = true;
            return new OASISResult<bool>(true) { Message = "Native local TON TVM source verified." };
        }
        catch (Exception error)
        {
            IsProviderActivated = false;
            return new OASISResult<bool> { IsError = true, ErrorCount = 1, Result = false,
                ErrorCode = error is TonStorageException native ? native.Code : "TON_ACTIVATION_FAILED",
                Message = "Native TON source or private-record validation failed.", Exception = error };
        }
        finally { _owner.Gate.Release(); }
    }
    public override OASISResult<bool> ActivateProvider() => ActivateProviderAsync().GetAwaiter().GetResult();
    public override async Task<OASISResult<bool>> DeActivateProviderAsync()
    {
        ResetPublicQueryActivation();
        if (_owner == null)
            return new OASISResult<bool>(true);

        await _owner.Gate.WaitAsync().ConfigureAwait(false);
        try { IsProviderActivated = false; return new OASISResult<bool>(true); }
        finally { _owner.Gate.Release(); }
    }
    public override OASISResult<bool> DeActivateProvider() => DeActivateProviderAsync().GetAwaiter().GetResult();
    public void Dispose()
    {
        ResetPublicQueryActivation();
        if (_owner == null)
        {
            _disposed = true;
            return;
        }

        _owner.Gate.Wait();
        try { if (_disposed) return; IsProviderActivated = false; _disposed = true; _owner.Private.Dispose(); }
        finally { _owner.Gate.Release(); }
    }

    private sealed class PublicQueryOnlyBackend : IKeyValueBackend
    {
        private static TonStorageException MissingStorage() =>
            new("TON_STORAGE_NOT_CONFIGURED", "Explicit native TVM storage options are required.");

        public Task<string> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromException<string>(MissingStorage());

        public Task<IReadOnlyList<string>> ListKeysAsync(string prefix, CancellationToken cancellationToken = default) =>
            Task.FromException<IReadOnlyList<string>>(MissingStorage());

        public Task PutAsync(string key, string value, CancellationToken cancellationToken = default) =>
            Task.FromException(MissingStorage());

        public Task DeleteAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromException(MissingStorage());

        public Task VerifyAsync(CancellationToken cancellationToken = default) =>
            Task.FromException(MissingStorage());
    }
}
