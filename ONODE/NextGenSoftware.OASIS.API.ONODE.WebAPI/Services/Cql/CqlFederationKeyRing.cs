using System;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>
/// X07 host composition for the federation cursor key ring shared by several WEB4 hosts/containers:
/// one persisted key directory (a shared volume) whose keys are encrypted at rest with an X.509
/// certificate every host holds, under one application name. Any host can then read a cursor another
/// host issued, and keys survive restarts and rotation. Never falls back to an ephemeral or per-user ring.
/// </summary>
public static class CqlFederationKeyRing
{
    public const string ApplicationName = "oasis-web4-cql-federation";

    public static OASISResult<IDataProtectionProvider> Create(string keyDirectory, X509Certificate2 certificate)
    {
        if (string.IsNullOrWhiteSpace(keyDirectory) || !Path.IsPathRooted(keyDirectory))
            return Error("CQL_KEY_RING_DIRECTORY_INVALID", "An absolute shared key directory is required.");
        if (certificate == null || !certificate.HasPrivateKey)
            return Error("CQL_KEY_RING_CERTIFICATE_INVALID", "A key-protection certificate with its private key is required.");
        try
        {
            var directory = Directory.CreateDirectory(keyDirectory);
            var provider = DataProtectionProvider.Create(directory,
                builder => builder.SetApplicationName(ApplicationName).ProtectKeysWithCertificate(certificate),
                certificate);
            return new OASISResult<IDataProtectionProvider>(provider);
        }
        catch (Exception cause)
        {
            return Error("CQL_KEY_RING_UNAVAILABLE", "The shared federation key ring could not be opened.", cause);
        }
    }

    private static OASISResult<IDataProtectionProvider> Error(string code, string message, Exception cause = null)
        => new OASISResult<IDataProtectionProvider> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
