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

    public const string KeyDirectoryVariable = "OASIS_CQL_FEDERATION_KEY_DIR";
    public const string CertificatePathVariable = "OASIS_CQL_FEDERATION_CERT_PATH";
    public const string CertificatePasswordVariable = "OASIS_CQL_FEDERATION_CERT_PASSWORD";
    public const string DeploymentContractVariable = "OASIS_CQL_FEDERATION_DEPLOYMENT_SHA256";

    /// <summary>Composes the WEB4 cursor host from the environment. Returns a null result when none of the
    /// X07 variables is set (continuation then stays refused with CQL_CURSOR_UNAVAILABLE). Any partial or
    /// invalid configuration is an error so a host never starts with an ephemeral or per-host ring.</summary>
    public static OASISResult<CqlFederationCursorHost> HostFromEnvironment(Func<string, string> read = null)
    {
        read ??= Environment.GetEnvironmentVariable;
        string directory = read(KeyDirectoryVariable), certificatePath = read(CertificatePathVariable),
            password = read(CertificatePasswordVariable), contract = read(DeploymentContractVariable);
        if (string.IsNullOrEmpty(directory) && string.IsNullOrEmpty(certificatePath) && string.IsNullOrEmpty(contract))
            return new OASISResult<CqlFederationCursorHost>((CqlFederationCursorHost)null);
        if (string.IsNullOrEmpty(directory) || string.IsNullOrEmpty(certificatePath) || string.IsNullOrEmpty(contract))
            return HostError("CQL_KEY_RING_CONFIGURATION_PARTIAL",
                $"{KeyDirectoryVariable}, {CertificatePathVariable} and {DeploymentContractVariable} must all be set.");
        X509Certificate2 certificate;
        try
        {
            certificate = X509CertificateLoader.LoadPkcs12FromFile(certificatePath, password,
                X509KeyStorageFlags.EphemeralKeySet);
        }
        catch (Exception cause)
        {
            return HostError("CQL_KEY_RING_CERTIFICATE_INVALID", "The key-protection certificate could not be loaded.", cause);
        }
        var ring = Create(directory, certificate);
        if (ring.IsError) return HostError(ring.ErrorCode, ring.Message, ring.Exception);
        try
        {
            return new OASISResult<CqlFederationCursorHost>(new CqlFederationCursorHost(ring.Result, contract));
        }
        catch (ArgumentException cause)
        {
            return HostError("CQL_KEY_RING_DEPLOYMENT_INVALID", cause.Message, cause);
        }
    }

    private static OASISResult<CqlFederationCursorHost> HostError(string code, string message, Exception cause = null)
        => new OASISResult<CqlFederationCursorHost> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };

    private static OASISResult<IDataProtectionProvider> Error(string code, string message, Exception cause = null)
        => new OASISResult<IDataProtectionProvider> { IsError = true, ErrorCount = 1, ErrorCode = code, Message = message, Exception = cause };
}
