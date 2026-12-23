using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.Common;
using System.Text.Json;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Linq;
using System;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    [ApiController]
    [Route("api/v1/onet")]
    [Authorize(AvatarType.Wizard)]
    public class ONETController : OASISControllerBase
    {
        private readonly ILogger<ONETController> _logger;

        // ONETManager owns long-running background loops (consensus voting, routing table maintenance, etc.)
        // and a P2P network connection - it must be a true process-wide singleton, not rebuilt per request.
        // ASP.NET Core creates a new ONETController instance per request, so previously storing the manager
        // as an instance field meant every single request reconstructed the whole ONET stack (including
        // spinning up new background Task.Run loops with no disposal of the old ones - a thread/task leak)
        // and the lock around it only ever protected a single-use instance field, never actually preventing
        // duplicate construction across requests. A static field shared by all controller instances fixes
        // both problems. The lazy-init is done via a cached Task (not Task.Run(...).Result, which blocked
        // the calling thread synchronously and risked deadlocking under a captured SynchronizationContext).
        private static Task<ONETManager> _onetManagerTask;
        private static readonly object _onetManagerLock = new object();

        public ONETController(ILogger<ONETController> logger)
        {
            _logger = logger;
        }

        private static Task<ONETManager> GetOnetManagerAsync()
            => GetOnetManagerStaticAsync();

        /// <summary>
        /// Exposed as internal so ONODEController can share the same singleton instance
        /// rather than constructing a second ONETManager with its own discovery loop.
        /// </summary>
        internal static Task<ONETManager> GetOnetManagerStaticAsync()
        {
            if (_onetManagerTask != null && !_onetManagerTask.IsFaulted && !_onetManagerTask.IsCanceled)
                return _onetManagerTask;

            lock (_onetManagerLock)
            {
                if (_onetManagerTask == null || _onetManagerTask.IsFaulted || _onetManagerTask.IsCanceled)
                    _onetManagerTask = InitializeOnetManagerAsync();
                return _onetManagerTask;
            }
        }

        private static async Task<ONETManager> InitializeOnetManagerAsync()
        {
            OASISResult<IOASISStorageProvider> providerResult = await OASISBootLoader.OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
            if (providerResult == null || providerResult.IsError || providerResult.Result == null)
                throw new InvalidOperationException($"Unable to initialize ONETManager because default provider activation failed: {providerResult?.Message}");

            var manager = new ONETManager(providerResult.Result, OASISBootLoader.OASISBootLoader.OASISDNA);
            await manager.InitializeAsync();
            return manager;
        }

        /// <summary>
        /// ONET configuration for this node. NodePrivateKey, ONETApiKey and BootstrapApiKey are always returned empty.
        /// </summary>
        [HttpGet("config")]
        public async Task<IActionResult> GetONETConfig()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).GetRedactedONETConfigAsync();
                return result.IsError ? StatusCode(500, result) : Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting ONET configuration");
                return StatusCode(500, new { message = "Error getting ONET configuration" });
            }
        }

        /// <summary>
        /// Update operator-editable ONET settings. Node identity (NodeId / keys) cannot be changed here; ONETApiKey
        /// is only replaced when a non-empty value is supplied.
        /// </summary>
        [HttpPut("config")]
        public async Task<IActionResult> UpdateONETConfig([FromBody] ONETConfig config)
        {
            if (config == null)
                return BadRequest(new { message = "The request body is required. Please provide an ONET configuration object." });
            try
            {
                var result = await (await GetOnetManagerAsync()).UpdateONETConfigAsync(config);
                return result.IsError ? BadRequest(new { message = result.Message, errors = result.InnerMessages }) : Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating ONET configuration");
                return StatusCode(500, new { message = "Error updating ONET configuration" });
            }
        }
        /// <summary>
        /// Get P2P network status
        /// </summary>
        [HttpGet("network/status")]
        public async Task<IActionResult> GetNetworkStatus()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).GetNetworkStatusAsync();
                return result.IsError ? StatusCode(500, result) : Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting network status");
                return StatusCode(500, new { message = "Error getting network status" });
            }
        }

        /// <summary>
        /// Get connected nodes (operator view).
        /// </summary>
        [HttpGet("network/nodes")]
        public async Task<IActionResult> GetConnectedNodes()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).GetConnectedNodesAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting connected nodes");
                return StatusCode(500, new { message = "Error getting connected nodes" });
            }
        }

        /// <summary>
        /// Peer exchange for ONET nodes. No avatar login: the caller authenticates as a registered node with
        /// X-ONET-NodeId, X-ONET-Timestamp (unix seconds) and X-ONET-Signature (ECDSA-P256 over
        /// ONETSecurity.BuildFreshSignedMessage(PeerExchangePurpose, nodeId, timestamp)). Each signature is
        /// accepted once. Returns a JSON array of NodeInfo.
        /// </summary>
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpGet("peers")]
        public async Task<IActionResult> GetPeers()
        {
            var nodeId = Request.Headers["X-ONET-NodeId"].FirstOrDefault();
            var timestamp = Request.Headers["X-ONET-Timestamp"].FirstOrDefault();
            var signature = Request.Headers["X-ONET-Signature"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(signature) || !long.TryParse(timestamp, out var unixSeconds))
                return Unauthorized(new { message = "X-ONET-NodeId, X-ONET-Timestamp and X-ONET-Signature headers are required." });

            try
            {
                var manager = await GetOnetManagerAsync();
                if (!await manager.VerifyFreshRequestSignatureAsync(nodeId, ONETSecurity.PeerExchangePurpose, unixSeconds, signature))
                    return Unauthorized(new { message = "Invalid, expired, replayed or unregistered node signature. Register via POST api/v1/onet/nodes/register first." });

                var result = await manager.GetConnectedNodesAsync();
                if (result.IsError)
                    return StatusCode(500, new { message = result.Message });

                return Ok(result.Result.Where(n => n.Id != nodeId).Select(n => new NextGenSoftware.OASIS.API.ONODE.Core.Network.NodeInfo
                {
                    Id = n.Id,
                    Address = n.Address,
                    Capabilities = n.Capabilities,
                    LastSeen = n.ConnectedAt,
                    IsActive = true,
                    PublicKey = n.PublicKey
                }).ToList());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting connected nodes");
                return StatusCode(500, new { message = "Error getting connected nodes" });
            }
        }

        /// <summary>
        /// Connect to a specific node
        /// </summary>
        [HttpPost("network/connect")]
        public async Task<IActionResult> ConnectToNode([FromBody] ConnectNodeRequest request)
        {
            if (request == null)
                return BadRequest(new { message = "The request body is required. Please provide a valid JSON body with NodeId and NodeAddress." });
            try
            {
                // The address is resolved once, must be public, and is the address that is dialled, as for registration.
                var address = request.NodeAddress;
                if (!string.IsNullOrWhiteSpace(address) && !address.StartsWith(ONETProtocol.HolochainAddressPrefix, StringComparison.Ordinal))
                {
                    var pinned = await ONETManager.ResolvePinnedNodeAddressAsync(address, HttpContext.RequestAborted);
                    if (pinned.IsError)
                        return BadRequest(new { message = pinned.Message });
                    address = pinned.Result;
                }

                var result = await (await GetOnetManagerAsync()).ConnectToNodeAsync(request.NodeId, address);
                if (result.IsError)
                {
                    // Why a connection failed is logged, never returned: the caller chose the address.
                    _logger.LogWarning("ONET connect to {NodeId} failed: {Reason}", request.NodeId, result.Message);
                    return BadRequest(new { message = "The node could not be connected." });
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error connecting to node");
                return StatusCode(500, new { message = "Error connecting to node" });
            }
        }

        /// <summary>
        /// Disconnect from a specific node
        /// </summary>
        [HttpPost("network/disconnect")]
        public async Task<IActionResult> DisconnectFromNode([FromBody] DisconnectNodeRequest request)
        {
            if (request == null)
                return BadRequest(new { message = "The request body is required. Please provide a valid JSON body with NodeId." });
            try
            {
                var result = await (await GetOnetManagerAsync()).DisconnectFromNodeAsync(request.NodeId);
                if (result.IsError)
                {
                    return BadRequest(new { message = result.Message, errors = result.InnerMessages });
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error disconnecting from node");
                return StatusCode(500, new { message = "Error disconnecting from node" });
            }
        }

        /// <summary>
        /// Get network statistics
        /// </summary>
        [HttpGet("network/stats")]
        public async Task<IActionResult> GetNetworkStats()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).GetNetworkStatsAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting network statistics");
                return StatusCode(500, new { message = "Error getting network statistics" });
            }
        }

        /// <summary>
        /// Start P2P network
        /// </summary>
        [HttpPost("network/start")]
        public async Task<IActionResult> StartNetwork()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).StartNetworkAsync();
                if (result.IsError)
                {
                    return BadRequest(new { message = result.Message, errors = result.InnerMessages });
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting network");
                return StatusCode(500, new { message = "Error starting network" });
            }
        }

        /// <summary>
        /// Stop P2P network
        /// </summary>
        [HttpPost("network/stop")]
        public async Task<IActionResult> StopNetwork()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).StopNetworkAsync();
                if (result.IsError)
                {
                    return BadRequest(new { message = result.Message, errors = result.InnerMessages });
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error stopping network");
                return StatusCode(500, new { message = "Error stopping network" });
            }
        }

        /// <summary>
        /// Get network topology
        /// </summary>
        [HttpGet("network/topology")]
        public async Task<IActionResult> GetNetworkTopology()
        {
            try
            {
                var result = await (await GetOnetManagerAsync()).GetNetworkTopologyAsync();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting network topology");
                return StatusCode(500, new { message = "Error getting network topology" });
            }
        }

        /// <summary>
        /// Register an ONODE's public key with this bootstrap server so it can verify the node's future ECDSA-signed
        /// requests (X-ONET-NodeId / X-ONET-Signature on GET peers). A key alone needs X-ONET-API-Key (ONETApiKey), a
        /// Wizard, or DNA ONET.AllowOpenNodeRegistration. A NodeAddress, which this server connects to and enrols as a
        /// peer, needs X-ONET-API-Key or a Wizard; it must be a public host, it is resolved once and the resolved address
        /// is used, it needs a fresh signature by the node key, and the node must answer there with its key. Nothing is
        /// kept when any of that fails. Each caller address may register at most ONETManager.MaxNodeRegistrationsPerSource nodes.
        /// </summary>
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpPost("nodes/register")]
        public async Task<IActionResult> RegisterNode([FromBody] RegisterNodeRequest request)
        {
            if (request == null)
                return BadRequest(new { message = "Request body is required with NodeId and PublicKey." });
            if (string.IsNullOrWhiteSpace(request.NodeId))
                return BadRequest(new { message = "NodeId is required." });
            if (string.IsNullOrWhiteSpace(request.PublicKey))
                return BadRequest(new { message = "PublicKey is required." });

            try
            {
                var manager = await GetOnetManagerAsync();
                var onet = (await manager.GetOASISDNAAsync()).Result?.OASIS?.ONET;

                var suppliedKey = Request.Headers[ONETNodeRegistrationHeaders.ApiKey].FirstOrDefault();
                var hasValidApiKey = false;
                if (!string.IsNullOrEmpty(suppliedKey))
                {
                    var apiKey = onet?.ONETApiKey;
                    if (string.IsNullOrWhiteSpace(apiKey) || !KeysMatch(suppliedKey, apiKey))
                        return Unauthorized(new { message = "Invalid X-ONET-API-Key header." });
                    hasValidApiKey = true;
                }

                var isWizard = Avatar?.AvatarType?.Value == AvatarType.Wizard;
                var hasAddress = !string.IsNullOrWhiteSpace(request.NodeAddress);
                if (hasAddress)
                {
                    if (!hasValidApiKey && !isWizard)
                        return Unauthorized(new { message = "Registering a NodeAddress requires X-ONET-API-Key or a Wizard." });
                }
                else if (!hasValidApiKey && !isWizard && onet?.AllowOpenNodeRegistration != true)
                {
                    return Unauthorized(new { message = "Node registration on this server requires X-ONET-API-Key or a Wizard." });
                }

                string? pinnedAddress = null;
                if (hasAddress)
                {
                    var pinned = await ONETManager.ResolvePinnedNodeAddressAsync(request.NodeAddress!, HttpContext.RequestAborted);
                    if (pinned.IsError)
                        return BadRequest(new { message = pinned.Message });
                    pinnedAddress = pinned.Result;
                }

                var source = SourceOf(HttpContext.Connection.RemoteIpAddress);
                if (!isWizard)
                {
                    var admitted = manager.AdmitNodeRegistration(source, request.NodeId);
                    if (admitted.IsError)
                        return StatusCode(429, new { message = admitted.Message });
                }

                // A key registered here is kept only if the whole registration succeeds when it comes with an address.
                var keyWasKnown = manager.HasNodePublicKey(request.NodeId);
                void Undo()
                {
                    if (!keyWasKnown) manager.RemoveNodePublicKey(request.NodeId);
                    if (!isWizard) manager.ReleaseNodeRegistration(source, request.NodeId);
                }

                if (!manager.RegisterNodePublicKey(request.NodeId, request.PublicKey))
                {
                    if (!isWizard) manager.ReleaseNodeRegistration(source, request.NodeId);
                    return BadRequest(new { message = "NodeId must be the lowercase hex SHA-256 of a valid ECDSA-P256 SubjectPublicKeyInfo PublicKey, and this server must have room for another node key." });
                }

                // Binding an address to a node id requires proof of the node's private key; otherwise anyone could
                // publish a real node's public key with their own address.
                if (hasAddress)
                {
                    if (!long.TryParse(Request.Headers[ONETNodeRegistrationHeaders.Timestamp].FirstOrDefault(), out var unixSeconds) ||
                        !await manager.VerifyFreshRequestSignatureAsync(request.NodeId, ONETSecurity.RegisterPurpose(request.NodeAddress!),
                            unixSeconds, Request.Headers[ONETNodeRegistrationHeaders.Signature].FirstOrDefault() ?? string.Empty))
                    {
                        Undo();
                        return Unauthorized(new { message = "Registering a NodeAddress requires X-ONET-Timestamp and X-ONET-Signature proving ownership of the node key." });
                    }

                    // Why the connection failed is logged here and never returned: the caller chose the address.
                    var connect = await manager.ConnectToNodeAsync(request.NodeId, pinnedAddress!);
                    if (connect.IsError)
                    {
                        Undo();
                        _logger.LogWarning("ONET node {NodeId} registered; its address {Address} did not verify: {Reason}",
                            request.NodeId, pinnedAddress, connect.Message);
                        return BadRequest(new { message = "The node address could not be verified, so nothing was registered." });
                    }
                }

                return Ok(new { message = "Node registered successfully.", nodeId = request.NodeId });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error registering node {NodeId}", request.NodeId);
                return StatusCode(500, new { message = "Error registering node" });
            }
        }

        /// <summary>
        /// Broadcast message to network
        /// </summary>
        [HttpPost("network/broadcast")]
        public async Task<IActionResult> BroadcastMessage([FromBody] BroadcastMessageRequest request)
        {
            if (request == null)
                return BadRequest(new { message = "The request body is required. Please provide a valid JSON body with Message and MessageType." });
            try
            {
                var result = await (await GetOnetManagerAsync()).BroadcastMessageAsync(request.Message, request.MessageType);
                if (result.IsError)
                {
                    return BadRequest(new { message = result.Message, errors = result.InnerMessages });
                }
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error broadcasting message");
                return StatusCode(500, new { message = "Error broadcasting message" });
            }
        }

        /// <summary>
        /// True when the supplied key equals the configured one. Both are hashed first, so the compare always runs over 32 bytes and
        /// neither where a guess differs nor the length of the real key shows in the time it takes.
        /// </summary>
        public static bool KeysMatch(string supplied, string expected)
            => System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(supplied ?? string.Empty)),
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(expected ?? string.Empty)));

        /// <summary>The registration cap's source for a caller: an IPv4-mapped IPv6 address counts as the IPv4 address it carries.</summary>
        public static string SourceOf(System.Net.IPAddress address)
            => address == null ? string.Empty : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
    }

    public class ConnectNodeRequest
    {
        public string NodeId { get; set; } = string.Empty;
        public string NodeAddress { get; set; } = string.Empty;
    }

    public class RegisterNodeRequest
    {
        public string NodeId { get; set; } = string.Empty;
        public string PublicKey { get; set; } = string.Empty;
        /// <summary>Optional externally-reachable address (host:port) for TCP peer connections.</summary>
        public string? NodeAddress { get; set; }
    }

    public class DisconnectNodeRequest
    {
        public string NodeId { get; set; } = string.Empty;
    }

    public class BroadcastMessageRequest
    {
        public string Message { get; set; } = string.Empty;
        public string MessageType { get; set; } = "general";
    }
}
