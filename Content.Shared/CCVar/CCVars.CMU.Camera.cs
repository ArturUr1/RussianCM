using Robust.Shared.Configuration;

namespace Content.Shared.CCVar;

public sealed partial class CCVars
{
    /// <summary>
    /// Enables the camera map UI. Disabled until map geometry is distributed without remote-grid PVS subscriptions.
    /// </summary>
    public static readonly CVarDef<bool> CMUCameraMapEnabled =
        CVarDef.Create("cmu.camera.map_enabled", false, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Enables runtime camera-network editing. Disabled until editing is scoped and separately authorized.
    /// </summary>
    public static readonly CVarDef<bool> CMUCameraEditorEnabled =
        CVarDef.Create("cmu.camera.editor_enabled", false, CVar.SERVERONLY | CVar.ARCHIVE);

    /// <summary>
    /// Recompute eye offset and rotation for the local player, current camera and registered auxiliary views.
    /// Off by default until measured on a live client.
    /// </summary>
    public static readonly CVarDef<bool> CMUClientEyeUpdateViewedOnly =
        CVarDef.Create("cmu.camera.client_eye_update_viewed_only", false, CVar.CLIENTONLY);
}
