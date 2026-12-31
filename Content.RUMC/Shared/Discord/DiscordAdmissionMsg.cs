using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._RuCM.Discord;

/// <summary>Private, server-to-client message. Never put this code in a disconnect reason.</summary>
public sealed class DiscordAdmissionMsg : NetMessage
{
    public const string LinkChannel = "https://discord.com/channels/1374886206579408927/1563896614769131552/";
    public Guid Code;
    public ulong MessageId;

    // Only the message can change when the bot recreates its panel. Never open an arbitrary URL.
    public static ulong GetMessageId(string link)
        => link.StartsWith(LinkChannel, StringComparison.Ordinal)
           && ulong.TryParse(link.AsSpan(LinkChannel.Length), out var id) && id != 0
            ? id
            : 1564779316913373194;

    public override MsgGroups MsgGroup => MsgGroups.Core;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
    {
        Code = buffer.ReadGuid();
        MessageId = buffer.ReadUInt64();
    }

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
    {
        buffer.Write(Code);
        buffer.Write(MessageId);
    }
}
