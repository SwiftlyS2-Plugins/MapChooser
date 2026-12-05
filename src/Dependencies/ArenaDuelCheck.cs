using System.Reflection;
using Microsoft.Extensions.Logging;
using SwiftlyS2.Shared;
using SwiftlyS2.Shared.Players;

namespace MapChooser.Dependencies;

/// <summary>Asks K4-Arenas, when it is installed, whether a player is in a live duel.</summary>
/// <remarks>Bound by name at runtime, so MapChooser neither references nor ships the arenas contract.</remarks>
public sealed class ArenaDuelCheck
{
    private const string InterfaceKey = "K4Arena.Api.v1";
    private const string AssemblyName = "K4-ArenaSharedApi";
    private const string TypeName = "K4ArenaSharedApi.IK4ArenaApi";

    private readonly ILogger _logger;
    private object? _api;
    private MethodInfo? _getOpponents;

    public ArenaDuelCheck(ILogger logger) => _logger = logger;

    public bool IsAvailable => _api is not null;

    public void Bind(IInterfaceManager interfaceManager)
    {
        _api = null;
        _getOpponents = null;

        if (!interfaceManager.HasSharedInterface(InterfaceKey)) return;

        try
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a.GetName().Name == AssemblyName)
                .Select(a => a.GetType(TypeName))
                .FirstOrDefault(t => t is not null);
            var getOpponents = type?.GetMethod("GetOpponents", new[] { typeof(IPlayer) });
            if (type is null || getOpponents is null)
            {
                _logger.LogWarning("MapChooser: {Key} is registered but GetOpponents was not found.", InterfaceKey);
                return;
            }

            _api = typeof(IInterfaceManager)
                .GetMethod(nameof(IInterfaceManager.GetSharedInterface))!
                .MakeGenericMethod(type)
                .Invoke(interfaceManager, new object[] { InterfaceKey });
            _getOpponents = getOpponents;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MapChooser: could not bind {Key}.", InterfaceKey);
        }
    }

    /// <summary>True while the player and at least one of their opponents are alive; false when the arenas API is unavailable.</summary>
    public bool IsDueling(IPlayer player)
    {
        if (_api is null || _getOpponents is null) return false;
        if (!IsAlive(player)) return false;

        try
        {
            return _getOpponents.Invoke(_api, new object[] { player }) is IEnumerable<IPlayer> opponents
                && opponents.Any(IsAlive);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "MapChooser: {Key} failed; the vote menu is no longer held.", InterfaceKey);
            _api = null;
            return false;
        }
    }

    private static bool IsAlive(IPlayer player) => player.IsValid && player.PlayerPawn?.Health > 0;
}
