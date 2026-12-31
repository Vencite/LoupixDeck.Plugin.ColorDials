using LoupixDeck.Plugin.ColorDials.Resolve;
using LoupixDeck.PluginSdk;

namespace LoupixDeck.Plugin.ColorDials.Commands;

/// <summary>The icon and readable name for a key label that Resolve sends to its panel.</summary>
internal sealed record KeyLook(string Icon, string Caption)
{
    public const string NoPalette = "Open a palette";

    /// <summary>Every label with a clear meaning. Others are shown as plain text.</summary>
    internal static readonly IReadOnlyDictionary<string, KeyLook> All = new Dictionary<string, KeyLook>(StringComparer.OrdinalIgnoreCase)
    {
        // Power windows
        ["CPW"] = new("circle", "Circle"),
        ["LPW"] = new("linear", "Linear"),
        ["PPW"] = new("polygon", "Polygon"),
        ["PCW"] = new("fountain-pen-tip", "Curve"),
        ["GPW"] = new("gradient", "Gradient"),
        ["Add"] = new("plus", "Add"),
        ["Del"] = new("trash-can-outline", "Delete"),
        ["On/Off"] = new("power", "On/Off"),
        ["Prev"] = new("chevron-left", "Previous"),
        ["Next"] = new("chevron-right", "Next"),
        ["Trk Bck"] = new("track-back", "Track Back"),
        ["Trk Fwd"] = new("track-forward", "Track Fwd"),

        // Ours, for the palettes with more than six dials
        [ResolveApp.MoreDials] = new("numeric-2-box-multiple-outline", "Dials 7-12"),
        [ResolveApp.FirstDials] = new("numeric-1-box-multiple-outline", "Dials 1-6"),

        // Palettes, in the two master menus and as links between palettes
        ["Primary"] = new("wheel", "Primary"),
        ["Primary Adj"] = new("bars", "Primary Adj"),
        ["Log"] = new("log", "Log"),
        ["Curves"] = new("curves", "Curves"),
        ["H Clip"] = new("high-clip", "High Clip"),
        ["High Clip"] = new("high-clip", "High Clip"),
        ["L Clip"] = new("low-clip", "Low Clip"),
        ["Low Clip"] = new("low-clip", "Low Clip"),
        ["Input Sizing"] = new("resize", "Sizing"),
        ["Sizing"] = new("resize", "Sizing"),
        ["Camera Raw"] = new("camera-outline", "Camera Raw"),
        ["RGB Mixer"] = new("palette-outline", "RGB Mixer"),
        ["Node"] = new("node", "Node"),
        ["HSL Q"] = new("eyedropper", "Qualifier"),
        ["HSL Q2"] = new("eyedropper", "Qualifier 2"),
        ["HSL Q 2"] = new("eyedropper", "Qualifier 2"),
        ["Window"] = new("window", "Windows"),
        ["Blur"] = new("water-outline", "Blur"),
        ["Key"] = new("key-outline", "Key"),
        ["Stereo 3D"] = new("video-3d", "Stereo 3D"),
        ["Gallery"] = new("image-multiple-outline", "Gallery"),
        ["Version"] = new("history", "Version"),

        // Nodes
        ["Append"] = new("node-serial", "Append"),
        ["Add Ser."] = new("node-serial", "Add Serial"),
        ["Add Par."] = new("node-parallel", "Add Parallel"),
        ["Add Lay."] = new("node-layer", "Add Layer"),
        ["Add Out."] = new("node-outside", "Add Outside"),
        ["Del Node"] = new("trash-can-outline", "Delete Node"),
        ["En/Dis Node"] = new("power", "Node On/Off"),
        ["En/Dis All"] = new("eye-off-outline", "All On/Off"),
        ["Next Node"] = new("node-next", "Next Node"),
        ["Prev Node"] = new("node-previous", "Prev Node"),

        // Primaries
        ["Auto Color"] = new("alpha-a-circle-outline", "Auto Color"),
        ["Cursor On"] = new("cursor-default-outline", "Panel Cursor"),
        ["Switch TL"] = new("movie-open-outline", "Clip/Timeline"),
        ["A/C Mode"] = new("sort", "Clip Order"),
        ["Base Mem"] = new("restore", "Reset Node"),
        ["Base Mem All"] = new("restore", "Reset Grades"),
        ["Base Mem Reset"] = new("restore", "Reset All"),

        // Sizing, camera and mixer
        ["H Flip"] = new("flip-horizontal", "H Flip"),
        ["V Flip"] = new("flip-vertical", "V Flip"),
        ["Project"] = new("folder-outline", "Project"),
        ["Camera"] = new("camera-outline", "Camera"),
        ["Default"] = new("restore", "Default"),
        ["Color/Monochrome"] = new("image-filter-black-white", "Color/Mono"),
        ["Preserve Lum level"] = new("lock-outline", "Keep Luma"),
        ["Swap Outputs"] = new("swap-horizontal", "Swap Outputs"),
        ["Rd & Gn"] = new("swap-horizontal", "Red / Green"),
        ["Gn & Bl"] = new("swap-horizontal", "Green / Blue"),
        ["Bl & Rd"] = new("swap-horizontal", "Blue / Red"),

        // Qualifier and key
        ["HSL Invert"] = new("invert-colors", "Invert HSL"),
        ["Invert All"] = new("invert-colors", "Invert All"),
        ["Invert"] = new("invert-colors", "Invert"),
        ["Highlight"] = new("auto-fix", "Highlight"),
        ["Outline"] = new("selection-ellipse", "Outline"),
        ["Matte Mask"] = new("drama-masks", "Matte / Mask"),
        ["Lock"] = new("lock-outline", "Lock"),

        // Gallery, wipes and versions
        ["Grab Still"] = new("camera-outline", "Grab Still"),
        ["Play Still"] = new("image-outline", "Play Still"),
        ["Prev Still"] = new("chevron-left", "Prev Still"),
        ["Next Still"] = new("chevron-right", "Next Still"),
        ["Wipe Type"] = new("view-split-vertical", "Wipe Type"),
        ["Invert Wipe"] = new("compare-horizontal", "Invert Wipe"),
        ["Ref Mode"] = new("compare", "Ref Mode"),
        ["Add Ver"] = new("plus", "Add Version"),
        ["Prev Ver"] = new("chevron-left", "Prev Version"),
        ["Next Ver"] = new("chevron-right", "Next Version"),
        ["Default Ver"] = new("restore", "Default Ver"),
        ["Preview Mem"] = new("eye-outline", "Preview Mem"),
        ["Orig Mem"] = new("history", "Original Mem"),

        // Stereo
        ["Left/Right"] = new("swap-horizontal", "Left/Right"),
        ["Stereo/Mono"] = new("video-3d", "Stereo/Mono"),
        ["Gang/Solo"] = new("link-variant", "Gang/Solo")
    };

    public static void Draw(IRenderCanvas canvas, string label)
    {
        if (All.TryGetValue(label, out var look))
        {
            TileStyle.Draw(canvas, look.Icon, look.Caption);
            return;
        }
        int width = canvas.Width, height = canvas.Height, margin = height / 15;
        // Opaque, because the button may still have its own text underneath.
        canvas.Clear(label.Length == 0 || label == NoPalette ? new PluginColor(0, 0, 0) : TileStyle.Back);
        if (label.Length > 0)
            canvas.DrawText(label, margin, margin, width - 2 * margin, height - 2 * margin, label == NoPalette ? TileStyle.Dim : TileStyle.Text, height / 7.5f);
    }
}
