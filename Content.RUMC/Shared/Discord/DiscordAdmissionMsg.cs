using Lidgren.Network;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared._RuCM.Discord;

/// <summary>Private, server-to-client message. Never put this code in a disconnect reason.</summary>
public sealed class DiscordAdmissionMsg : NetMessage
{
    public Guid Code;
    public override MsgGroups MsgGroup => MsgGroups.Core;

    public override void ReadFromBuffer(NetIncomingMessage buffer, IRobustSerializer serializer)
        => Code = buffer.ReadGuid();

    public override void WriteToBuffer(NetOutgoingMessage buffer, IRobustSerializer serializer)
        => buffer.Write(Code);
}
