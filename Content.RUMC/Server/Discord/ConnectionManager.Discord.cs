using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Content.Server._RuCM.Discord;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RuCM.Discord;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.Connection;

public sealed partial class ConnectionManager
{
    // Robust passes the same NetUserData instance from authentication to the channel.
    // Key by this handshake, never by account ID (a reconnect may overlap an old session).
    // An abandoned handshake leaves no strong reference to its code.
    private readonly ConditionalWeakTable<NetUserData, Challenge> _discordChallenges = new();
    private sealed class Challenge(Guid code)
    {
        public readonly Guid Code = code;
    }

    private bool DiscordRequired => _cfg.GetCVar(DiscordLinkingCVars.Required);

    private void InitializeDiscordAdmission()
    {
        if (DiscordRequired && (string.IsNullOrWhiteSpace(_cfg.GetCVar(RMCCVars.RMCDiscordToken)) ||
                                string.IsNullOrWhiteSpace(_cfg.GetCVar(DiscordLinkingCVars.Channel))))
        {
            _sawmill.Warning("Discord linking is required but the local bot or channel is unconfigured. " +
                             "New players need a working link bot sharing this database.");
        }

        _netMgr.RegisterNetMessage<DiscordAdmissionMsg>();
        _netMgr.Connected += SendDiscordChallenge;
    }

    public bool IsDiscordLinkPending(ICommonSession session)
        => session.Channel != null && _discordChallenges.TryGetValue(session.Channel.UserData, out _);

    internal async Task<bool> CheckDiscordAdmission(NetConnectingArgs args)
    {
        if (args.IsDenied)
            return false;

        try
        {
            if (await _db.GetDiscordAdmissionCode(args.UserId.UserId) is not { } code)
                return true;

            _discordChallenges.Add(args.UserData, new Challenge(code));
            return false;
        }
        catch (Exception)
        {
            _sawmill.Error("Discord account check failed for {UserId}", args.UserId);
            args.Deny(_loc.GetString("rucm-discord-link-unavailable"));
            return false;
        }
    }

    private void SendDiscordChallenge(object? sender, NetChannelArgs args)
    {
        var channel = args.Channel;
        if (!_discordChallenges.TryGetValue(channel.UserData, out var challenge))
            return;

        // Use the authenticated channel. A denial would expose the code in transport logs.
        // GameTicker never calls JoinGame on this connection, even if the client ignores us.
        Timer.Spawn(TimeSpan.FromSeconds(5), () =>
        {
            if (channel.IsConnected)
                channel.Disconnect(_loc.GetString("rucm-discord-required"));
        });
        var panel = _cfg.GetCVar(RMCCVars.RMCDiscordAccountLinkingMessageLink);
        channel.SendMessage(new DiscordAdmissionMsg
        {
            Code = challenge.Code,
            MessageId = DiscordAdmissionMsg.GetMessageId(panel),
        });
    }
}
