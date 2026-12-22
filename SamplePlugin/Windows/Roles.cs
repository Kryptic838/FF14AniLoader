using System;
using Dalamud.Bindings.ImGui;
using Penumbra.Api.IpcSubscribers;

namespace SamplePlugin.Windows;

public partial class MainWindow
{
    private string role = "";

    private void DrawRole()
    {
        ImGui.Text("My role:");
        ImGui.SameLine();
        if (ImGui.RadioButton("Mod default", role == "")) role = "";
        ImGui.SameLine();
        if (ImGui.RadioButton("Male", role == "male")) role = "male";
        ImGui.SameLine();
        if (ImGui.RadioButton("Female", role == "female")) role = "female";
    }

    private void ApplyRole(Guid collection, string folder)
    {
        if (role == "") return;

        var groups = new GetAvailableModSettings(Plugin.PluginInterface).Invoke(folder);
        if (groups == null) return;

        foreach (var (group, info) in groups)
        {
            foreach (var option in info.Item1)
            {
                var text = option.ToLowerInvariant();
                var isFemale = text.Contains("female");
                var matches = role == "female" ? isFemale : !isFemale && text.Contains("male");
                if (!matches) continue;

                new TrySetModSetting(Plugin.PluginInterface)
                    .Invoke(collection, folder, group, option);
                break;
            }
        }
    }
}
