using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers
{
    public partial class HyperDriveController
    {

        /// <summary>
        /// Gets the current HyperDrive configuration
        /// </summary>
        [HttpGet("config")]
        public ActionResult<OASISResult<OASISHyperDriveConfig>> GetConfiguration()
        {
            try
            {
                var config = _configManager.GetConfiguration();
                var result = new OASISResult<OASISHyperDriveConfig>
                {
                    Result = config,
                    Message = "HyperDrive configuration retrieved successfully."
                };
                result.MetaData["effectiveMode"] = OASISDNAManager.OASISDNA?.OASIS?.HyperDriveMode ?? HyperDriveModes.V2;
                result.MetaData["effectiveConfigurationSource"] = _providerManager.EffectiveHyperDriveConfigurationSource;
                result.MetaData["effectiveConfigurationAppliedUtc"] =
                    _providerManager.EffectiveHyperDriveConfigurationAppliedUtc.ToString("O");
                result.MetaData["effectiveAutoFailoverEnabled"] = _providerManager.IsAutoFailOverEnabled.ToString();
                result.MetaData["effectiveAutoReplicationEnabled"] = _providerManager.IsAutoReplicationEnabled.ToString();
                result.MetaData["effectiveAutoLoadBalancingEnabled"] = _providerManager.IsAutoLoadBalanceEnabled.ToString();
                result.MetaData["effectiveFailoverProviders"] = _providerManager.GetProviderAutoFailOverListAsString();
                result.MetaData["effectiveReplicationProviders"] = _providerManager.GetProvidersThatAreAutoReplicatingAsString();
                result.MetaData["effectiveLoadBalancingProviders"] = _providerManager.GetProviderAutoLoadBalanceListAsString();

                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<OASISHyperDriveConfig>
                {
                    IsError = true,
                    Message = $"Error retrieving HyperDrive configuration: {ex.Message}",
                    Exception = ex
                });
            }
        }

        /// <summary>
        /// Gets/sets HyperDrive mode (Legacy | OASISHyperDrive2)
        /// </summary>
        [HttpGet("mode")]
        public ActionResult<OASISResult<string>> GetHyperDriveMode()
        {
            try
            {
                var dna = OASISDNAManager.OASISDNA.OASIS;
                var mode = dna?.HyperDriveMode ?? HyperDriveModes.V2;
                var result = new OASISResult<string> { Result = mode, Message = "HyperDrive mode retrieved." };
                result.MetaData["effectiveConfigurationSource"] = _providerManager.EffectiveHyperDriveConfigurationSource;
                result.MetaData["effectiveConfigurationAppliedUtc"] =
                    _providerManager.EffectiveHyperDriveConfigurationAppliedUtc.ToString("O");
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<string> { IsError = true, Message = ex.Message, Exception = ex });
            }
        }

        [Authorize(AvatarType.Wizard)]
        [HttpPut("mode")]
        public async Task<ActionResult<OASISResult<bool>>> SetHyperDriveMode([FromBody] string mode)
        {
            if (string.IsNullOrWhiteSpace(mode))
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide the HyperDrive mode value." });
            try
            {
                var dna = OASISDNAManager.OASISDNA.OASIS;
                if (dna == null)
                    return BadRequest(new OASISResult<bool> { IsError = true, ErrorCode = "OASIS_DNA_NOT_LOADED", Message = "OASIS DNA is not loaded." });

                string normalizedMode = mode.Trim();
                if (!string.Equals(normalizedMode, HyperDriveModes.Legacy, StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(normalizedMode, HyperDriveModes.V2, StringComparison.OrdinalIgnoreCase))
                    return BadRequest(new OASISResult<bool>
                    {
                        IsError = true,
                        ErrorCode = "HYPERDRIVE_MODE_INVALID",
                        Message = $"Unsupported HyperDrive mode '{mode}'. Valid values are '{HyperDriveModes.Legacy}' and '{HyperDriveModes.V2}'."
                    });

                normalizedMode = string.Equals(normalizedMode, HyperDriveModes.V2, StringComparison.OrdinalIgnoreCase)
                    ? HyperDriveModes.V2 : HyperDriveModes.Legacy;
                var compatibility = _providerManager.ValidateHyperDriveModeTransition(normalizedMode);
                if (compatibility.IsError) return BadRequest(compatibility);
                string previousMode = dna.HyperDriveMode;
                dna.HyperDriveMode = normalizedMode;
                OASISResult<bool> saveResult = await OASISDNAManager.SaveDNAAsync();
                if (saveResult == null || saveResult.IsError || !saveResult.Result)
                {
                    dna.HyperDriveMode = previousMode;
                    return BadRequest(saveResult ?? new OASISResult<bool>
                    {
                        IsError = true,
                        ErrorCode = "HYPERDRIVE_MODE_SAVE_FAILED",
                        Message = "Saving the HyperDrive mode returned no result."
                    });
                }

                OASISResult<bool> applyResult = normalizedMode == HyperDriveModes.V2
                    ? _providerManager.ApplyHyperDriveConfiguration(dna.OASISHyperDriveConfig)
                    : _providerManager.ApplyLegacyStorageProviderConfiguration(dna.StorageProviders);
                if (applyResult.IsError)
                {
                    dna.HyperDriveMode = previousMode;
                    OASISResult<bool> rollbackResult = await OASISDNAManager.SaveDNAAsync();
                    return BadRequest(new OASISResult<bool>
                    {
                        IsError = true,
                        ErrorCode = applyResult.ErrorCode ?? "HYPERDRIVE_MODE_APPLY_FAILED",
                        Message = rollbackResult != null && !rollbackResult.IsError && rollbackResult.Result
                            ? $"The runtime rejected mode '{normalizedMode}' and DNA was rolled back. {applyResult.Message}"
                            : $"The runtime rejected mode '{normalizedMode}', and DNA rollback failed. {applyResult.Message} {rollbackResult?.Message}"
                    });
                }

                return Ok(new OASISResult<bool> { Result = true, Message = $"HyperDrive mode '{normalizedMode}' is persisted and active." });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool> { IsError = true, Message = ex.Message, Exception = ex });
            }
        }

        /// <summary>
        /// Updates the HyperDrive configuration
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPut("config")]
        public ActionResult<OASISResult<bool>> UpdateConfiguration([FromBody] OASISHyperDriveConfig config)
        {
            if (config == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid HyperDrive configuration object." });
            try
            {
                var result = _configManager.UpdateConfiguration(config);
                if (result.IsError)
                {
                    return BadRequest(result);
                }
                else
                {
                    return Ok(result);
                }
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error updating HyperDrive configuration: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Validates the current configuration
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("config/validate")]
        public ActionResult<OASISResult<bool>> ValidateConfiguration()
        {
            try
            {
                var result = _configManager.ValidateConfiguration();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error validating configuration: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Resets configuration to defaults
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("config/reset")]
        public ActionResult<OASISResult<bool>> ResetConfiguration()
        {
            try
            {
                var result = _configManager.ResetToDefaults();
                return Ok(result);
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error resetting configuration: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Gets performance metrics for all providers
        /// </summary>
        [HttpGet("metrics")]
        public ActionResult<OASISResult<Dictionary<ProviderType, ProviderPerformanceMetrics>>> GetMetrics()
        {
            try
            {
                var metrics = _performanceMonitor.GetAllMetrics();
                return Ok(new OASISResult<Dictionary<ProviderType, ProviderPerformanceMetrics>>
                {
                    Result = metrics,

                    Message = "Performance metrics retrieved successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<Dictionary<ProviderType, ProviderPerformanceMetrics>>
                {
                    IsError = true,
                    Message = $"Error retrieving metrics: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Gets performance metrics for a specific provider
        /// </summary>
        [HttpGet("metrics/{providerType}")]
        public ActionResult<OASISResult<ProviderPerformanceMetrics>> GetProviderMetrics(ProviderType providerType)
        {
            try
            {
                var metrics = _performanceMonitor.GetMetrics(providerType);
                if (metrics != null)
                {
                    return Ok(new OASISResult<ProviderPerformanceMetrics>
                    {
                        Result = metrics,

                        Message = $"Performance metrics for {providerType} retrieved successfully."
                    });
                }
                else
                {
                    return NotFound(new OASISResult<ProviderPerformanceMetrics>
                    {
                        IsError = true,
                        Message = $"No metrics found for provider {providerType}"
                    });
                }
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<ProviderPerformanceMetrics>
                {
                    IsError = true,
                    Message = $"Error retrieving metrics for {providerType}: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Gets active connection counts for all providers
        /// </summary>
        [HttpGet("connections")]
        public ActionResult<OASISResult<Dictionary<ProviderType, int>>> GetConnectionCounts()
        {
            try
            {
                var connections = new Dictionary<ProviderType, int>();
                var config = _configManager.GetConfiguration();

                foreach (var provider in config.LoadBalancingProviders)
                {
                    if (Enum.TryParse<ProviderType>(provider, out var providerType))
                    {
                        connections[providerType] = _performanceMonitor.GetActiveConnections(providerType);
                    }
                }

                return Ok(new OASISResult<Dictionary<ProviderType, int>>
                {
                    Result = connections,

                    Message = "Connection counts retrieved successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<Dictionary<ProviderType, int>>
                {
                    IsError = true,
                    Message = $"Error retrieving connection counts: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Gets the best provider based on current strategy
        /// </summary>
        [HttpGet("best-provider")]
        public ActionResult<OASISResult<ProviderType>> GetBestProvider([FromQuery] LoadBalancingStrategy? strategy = null)
        {
            try
            {
                var config = _configManager.GetConfiguration();
                var availableProviders = config.LoadBalancingProviders?.Select(p => Enum.TryParse<ProviderType>(p, out var providerType) ? providerType : ProviderType.None).Where(p => p != ProviderType.None).ToList() ?? new List<ProviderType>();
                var selectedStrategy = strategy ?? (Enum.TryParse<LoadBalancingStrategy>(config.DefaultStrategy, out var defaultStrategy) ? defaultStrategy : LoadBalancingStrategy.RoundRobin);

                var bestProvider = _performanceMonitor.GetBestProvider(availableProviders, selectedStrategy);

                return Ok(new OASISResult<ProviderType>
                {
                    Result = bestProvider,

                    Message = $"Best provider selected using {selectedStrategy} strategy."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<ProviderType>
                {
                    IsError = true,
                    Message = $"Error selecting best provider: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Records a request for performance tracking
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("record-request")]
        public ActionResult<OASISResult<bool>> RecordRequest([FromBody] RecordRequestModel request)
        {
            if (request == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid record request (ProviderType, Success, ResponseTimeMs, Cost)." });
            try
            {
                _performanceMonitor.RecordRequest(
                    request.ProviderType,
                    request.Success,
                    request.ResponseTimeMs,
                    request.Cost
                );

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = "Request recorded successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error recording request: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Records connection activity
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("record-connection")]
        public ActionResult<OASISResult<bool>> RecordConnection([FromBody] RecordConnectionModel request)
        {
            if (request == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid record connection (ProviderType, IsConnecting)." });
            try
            {
                _performanceMonitor.RecordConnection(request.ProviderType, request.IsConnecting);

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = "Connection activity recorded successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error recording connection: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Updates geographic information for a provider
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPut("geographic/{providerType}")]
        public ActionResult<OASISResult<bool>> UpdateGeographicInfo(ProviderType providerType, [FromBody] GeographicInfo geoInfo)
        {
            if (geoInfo == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid GeographicInfo object." });
            try
            {
                _performanceMonitor.UpdateGeographicInfo(providerType, geoInfo);

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = $"Geographic information for {providerType} updated successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error updating geographic info: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Updates cost analysis for a provider
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPut("cost/{providerType}")]
        public ActionResult<OASISResult<bool>> UpdateCostAnalysis(ProviderType providerType, [FromBody] CostAnalysis costAnalysis)
        {
            if (costAnalysis == null)
                return BadRequest(new OASISResult<bool> { IsError = true, Message = "The request body is required. Please provide a valid CostAnalysis object." });
            try
            {
                _performanceMonitor.UpdateCostAnalysis(providerType, costAnalysis);

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = $"Cost analysis for {providerType} updated successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error updating cost analysis: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Resets metrics for a specific provider
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("metrics/{providerType}/reset")]
        public ActionResult<OASISResult<bool>> ResetProviderMetrics(ProviderType providerType)
        {
            try
            {
                _performanceMonitor.ResetMetrics(providerType);

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = $"Metrics for {providerType} reset successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error resetting metrics: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Resets all metrics
        /// </summary>
        [Authorize(AvatarType.Wizard)]
        [HttpPost("metrics/reset-all")]
        public ActionResult<OASISResult<bool>> ResetAllMetrics()
        {
            try
            {
                _performanceMonitor.ResetAllMetrics();

                return Ok(new OASISResult<bool>
                {
                    Result = true,

                    Message = "All metrics reset successfully."
                });
            }
            catch (Exception ex)
            {
                return BadRequest(new OASISResult<bool>
                {
                    IsError = true,
                    Message = $"Error resetting all metrics: {ex.Message}"
                });
            }
        }
    }
}
