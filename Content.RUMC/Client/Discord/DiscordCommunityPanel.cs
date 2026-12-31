using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._RuCM.Discord;

public sealed partial class DiscordCommunityPanel : PanelContainer
{
    internal const string Invite = "https://discord.gg/bC4xFz8p8n";
    internal const string LinkMessage = "https://discord.com/channels/1374886206579408927/1563896614769131552/1564779316913373194";

    public DiscordCommunityPanel()
    {
        PanelOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex("#19191B"),
            BorderThickness = new Thickness(2),
            BorderColor = Color.FromHex("#414144"),
        };
        var body = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(9),
            SeparationOverride = 9,
        };
        AddChild(body);
        var header = new StripedHeader();
        body.AddChild(header);
        var text = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(3, 8),
            SeparationOverride = 1,
        };
        header.AddChild(text);
        var resources = IoCManager.Resolve<IResourceCache>();
        text.AddChild(new Label
        {
            Text = Loc.GetString("rucm-discord-community"),
            FontOverride = CmuLobbyFonts.Strong(resources, 19),
            FontColorOverride = Color.FromHex("#DF435D"),
            Align = Label.AlignMode.Center,
            ClipText = true,
        });
        text.AddChild(new Label
        {
            Text = Loc.GetString("rucm-discord-join"),
            FontOverride = CmuLobbyFonts.Body(resources, 13),
            FontColorOverride = Color.FromHex("#C3C3C7"),
            Align = Label.AlignMode.Center,
            ClipText = true,
        });
        var invite = ActionButton("Discord", true, 17);
        invite.ToolTip = Invite;
        invite.OnPressed += _ => IoCManager.Resolve<IUriOpener>().OpenUri(Invite);
        body.AddChild(invite);
    }

    internal static Button ActionButton(string caption, bool primary = false, int size = 14)
    {
        var button = new Button
        {
            Text = caption,
            TextAlign = Label.AlignMode.Center,
            MinHeight = 38,
            ClipText = true,
        };
        button.Label.HorizontalExpand = true;
        button.Label.FontOverride = CmuLobbyFonts.Strong(IoCManager.Resolve<IResourceCache>(), size);
        button.Label.FontColorOverride = Color.White;
        void Paint(bool hover) => button.StyleBoxOverride = new StyleBoxFlat
        {
            BackgroundColor = Color.FromHex(primary
                ? (hover ? "#5865F2" : "#4952DC")
                : (hover ? "#53577C" : "#393C57")),
        };
        button.OnMouseEntered += _ => Paint(true);
        button.OnMouseExited += _ => Paint(false);
        Paint(false);
        return button;
    }

    private sealed partial class StripedHeader : Control
    {
        // Reuse the vertices across frames. The client sandbox rejects stackalloc in drawing code.
        private readonly Vector2[] _quad = new Vector2[4];

        public StripedHeader() => RectClipContent = true;

        protected override void Draw(DrawingHandleScreen handle)
        {
            base.Draw(handle);
            var h = PixelHeight;
            var w = PixelWidth;
            handle.DrawRect(PixelSizeBox, Color.FromHex("#222225"));
            var stripe = Color.FromHex("#29292C");
            var d = 15 * UIScale;
            for (float x = -h - d; x < w; x += 32 * UIScale)
            {
                _quad[0] = new Vector2(x, 0);
                _quad[1] = new Vector2(x + d, 0);
                _quad[2] = new Vector2(x + h, h);
                _quad[3] = new Vector2(x + h + d, h);
                handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _quad, stripe);
            }
            var border = Color.FromHex("#545456");
            handle.DrawRect(new UIBox2(0, 0, w, 2 * UIScale), border);
            handle.DrawRect(new UIBox2(0, h - 2 * UIScale, w, h), border);
        }
    }
}
