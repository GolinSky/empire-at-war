using System;
using EmpireAtWar.Platform.Settings;
using EmpireAtWar.Ui.Base.Tooltip;

namespace EmpireAtWar.Ui.Menu.Settings
{
    /// <summary>
    /// Tooltip texts for the settings screen: one per control label, plus the key-binding rows.
    /// </summary>
    internal static class SettingsTooltips
    {
        public static TooltipContent DescribeBinding(KeyBindingRowState row, bool isReset) =>
            new TooltipContent(title: row.ActionLabel,
                description: isReset ? "Restore this binding to its default." : "Click, then press a key or button to rebind. Escape cancels.",
                shortcut: row.BindingLabel);

        public static string Describe(string key, SettingsModel model) => key switch
        {
            "Apply" => "Apply and save changes. Display changes require confirmation.",
            "Discard" => "Discard changes and restore the saved settings.",
            "Defaults" => "Restore default settings in the current draft. Apply to save them.",
            "Close" => "Close settings. Unsaved changes require a choice.",
            "Pan speed" => $"Camera pan speed: {model.PanSpeed:0.#}.",
            "Zoom speed" => $"Camera zoom speed: {model.ZoomSpeed:0.#}.",
            "Edge scrolling" => $"Move the camera at screen edges. Currently {(model.EdgeScrolling ? "On" : "Off")}.",
            "Show tutorial hints" => $"Show short in-match hints for controls and new situations. Currently {(model.ShowHints ? "On" : "Off")}.",
            "Show FPS counter" => $"Show the frames-per-second counter during battle. Currently {(model.ShowFps ? "On" : "Off")}.",
            "Reset hints" => "Show every hint again from the next match. Applies immediately.",
            "Ships use power abilities automatically" =>"Automatically use eligible ship power abilities. Individual selection pauses new automatic starts; running abilities keep their ordinary duration and cooldown.",
            "Share gameplay statistics" => $"Send gameplay statistics such as match results and performance. Crash diagnostics are collected separately. Currently {(model.ShareUsageData ? "On" : "Off")}.",
            "Write battle log files" => $"Save battle logs (AI, orders, network, navigation) as files for bug reports. Currently {(model.WriteBattleLogFiles ? "On" : "Off")}.",
            "Detailed console logs" => $"Write extra AI and online messages to the game log. Currently {(model.DetailedConsoleLogs ? "On" : "Off")}.",
            "Invert zoom" => $"Reverse camera zoom input. Currently {(model.InvertZoom ? "On" : "Off")}.",
            "Master volume" => "Overall game volume. Changes are heard immediately.",
            "Music volume" => "Volume of the soundtrack.",
            "Voice volume" => "Volume of unit acknowledgements and alerts.",
            "Effects volume" => "Volume of weapons, engines, and explosions.",
            "Mute when unfocused" => $"Silence the game while its window is in the background. Currently {(model.MuteWhenUnfocused ? "On" : "Off")}.",
            "VSync" => $"Synchronize presentation with the display refresh rate. Currently {(model.VSync ? "On" : "Off")}.",
            "Window mode" => "Choose fullscreen or windowed display mode.",
            "Resolution" => "Choose the output resolution. Borderless scales to fill the monitor and adds letterbox bars when aspect ratios differ.",
            "Monitor" => "Move the game to another monitor. Keep the change within 15 seconds or the previous display is restored.",
            "Refresh Rate" => "Choose refresh rate in exclusive fullscreen on Windows. Other modes use the monitor refresh rate.",
            "Quality" => "Choose the graphics quality preset.",
            "Nebula" => $"Render volumetric nebula clouds. Currently {(model.NebulaEnabled ? "On" : "Off")}.",
            "Render resolution" => $"Render the 3D scene at {model.RenderResolution:P0} of the display resolution; the interface stays sharp.",
            "Upscaler" => "Choose how a reduced render resolution is upscaled to the display. STP, DLSS and FSR 3 also anti-alias the image.",
            "Anti-aliasing" => "Smooth jagged edges. MSAA smooths geometry edges; FXAA and SMAA filter the finished image; TAA smooths over several frames and can blur motion. Locked while STP, DLSS or FSR 3 is selected: they anti-alias the image themselves.",
            "Frame rate" => "Set the frame rate limit. VSync may override it.",
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
    }
}
