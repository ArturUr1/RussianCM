using System.Linq;
using System.Threading.Tasks;
using Discord;

namespace Content.Server._RuCM.Discord;

public static class DiscordLinkPanel
{
    public const string Component = "link-ss14-account";
    internal const string CodeField = "account_code";

    internal static Modal CreateForm(string title, string label)
        => new ModalBuilder().WithTitle(title).WithCustomId(Component)
            .AddTextInput(label, CodeField, minLength: 36, maxLength: 36, required: true).Build();

    internal static bool TryParseCode(string? text, out Guid code)
        => Guid.TryParseExact(text, "D", out code) && code != Guid.Empty;

    public static async Task<IUserMessage> Publish(IMessageChannel channel, ulong bot,
        string text, string button, RequestOptions options)
        => await PublishPanel(channel, bot, Component, text, null,
            new ComponentBuilder().WithButton(button, Component).Build(), options); // CMU14

    // CMU14 method: reuse existing bot panels on reconnect, including in the moderation channel.
    internal static async Task<IUserMessage> PublishPanel(IMessageChannel channel, ulong bot,
        string marker, string? text, Embed? embed, MessageComponent components, RequestOptions options)
    {
        IUserMessage? panel = null;
        // Search lazily, stopping at our first panel. A failed search never creates a speculative duplicate.
        await foreach (var batch in channel.GetMessagesAsync(int.MaxValue, options: options))
        {
            panel = batch.OfType<IUserMessage>().FirstOrDefault(m => m.Author.Id == bot
                && m.Components.OfType<ActionRowComponent>().SelectMany(r => r.Components)
                    .OfType<ButtonComponent>().Any(b => b.CustomId == marker)); // CMU14
            if (panel != null)
                break;
        }
        // CMU14 Discord Begin
        if (panel == null)
            return await channel.SendMessageAsync(text, embed: embed, components: components, options: options,
                allowedMentions: AllowedMentions.None);
        await panel.ModifyAsync(p =>
        {
            if (text != null)
                p.Content = text;
            if (embed != null)
                p.Embed = embed;
            p.Components = components;
            p.AllowedMentions = AllowedMentions.None;
        }, options);
        // CMU14 End
        return panel;
    }
}
