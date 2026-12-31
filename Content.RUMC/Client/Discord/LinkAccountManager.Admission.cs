using Content.Shared._RuCM.Discord;
using Robust.Client;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.LinkAccount;

public sealed partial class LinkAccountManager
{
    internal sealed class Challenge(Guid code, ulong messageId, string address, ushort port, bool retry)
    {
        public readonly Guid Code = code;
        public readonly ulong MessageId = messageId;
        public readonly string Address = address;
        public readonly ushort Port = port;
        public readonly bool Retry = retry;
    }

    internal bool CheckingLink { get; set; }

    internal Challenge? Admission { get; set; }

    private void OnDiscordAdmission(DiscordAdmissionMsg message)
    {
        var channel = message.MsgChannel;
        if (message.Code == Guid.Empty || channel != _net.ServerChannel || Admission != null)
            return;

        var endpoint = channel.RemoteEndPoint;
        Admission = new Challenge(message.Code, message.MessageId, endpoint.Address.ToString(),
            (ushort) endpoint.Port, CheckingLink);
        // Finish processing this batch of packets before resetting the client network.
        Timer.Spawn(0, () =>
        {
            if (channel == _net.ServerChannel && Admission != null)
                IoCManager.Resolve<IBaseClient>().DisconnectFromServer(Loc.GetString("rucm-discord-required"));
        });
    }
}
