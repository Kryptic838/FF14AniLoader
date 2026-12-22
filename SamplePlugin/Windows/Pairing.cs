using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace SamplePlugin.Windows;

public partial class MainWindow
{
    private const string Tag = "[EmoteSync]";
    private (ushort Id, string Mod)? hosting, invite;
    private string host = "";
    private bool accepted;
    private DateTime groupAt;
    private readonly HashSet<string> ready = new();

    private void InitGroup() => Plugin.ChatGui.ChatMessage += OnChat;
    private void DisposeGroup() => Plugin.ChatGui.ChatMessage -= OnChat;

    private unsafe void PartySay(string text)
    {
        var str = Utf8String.FromString($"/p {Tag} {text}".Replace("\n", " "));
        UIModule.Instance()->ProcessChatBoxEntry(str);
        str->Dtor(true);
    }

    private void Invite(ushort id, string mod)
    {
        hosting = (id, mod);
        invite = null;
        ready.Clear();
        groupAt = DateTime.UtcNow;
        PartySay($"ask {id} {mod}");
    }

    private void PlayMatch(ushort id, string mod)
    {
        if (entries == null) LoadMods();
        var match = entries!.FirstOrDefault(e => e.Id == id && e.Mod == mod);
        if (match.Folder == null)
        {
            Plugin.ChatGui.Print($"You don't have the mod: {mod}");
            return;
        }
        queueRunning = false;
        Play(match.Folder, id);
    }

    private void OnChat(IHandleableChatMessage msg)
    {
        if (msg.LogKind != XivChatType.Party && msg.LogKind != XivChatType.CrossParty) return;

        var parts = msg.Message.TextValue.Split(' ', 4);
        if (parts.Length < 4 || parts[0] != Tag || !ushort.TryParse(parts[2], out var id)) return;
        var request = (id, parts[3]);

        var sender = msg.Sender.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        var mine = msg.Sender.TextValue.Contains(Plugin.PlayerState.CharacterName);
        var from = sender?.PlayerName ?? msg.Sender.TextValue;

        if (parts[1] == "ask" && !mine)
        {
            invite = request;
            host = from;
            accepted = false;
            hosting = null;
            groupAt = DateTime.UtcNow;
            IsOpen = true;
        }
        else if (parts[1] == "yes" && !mine && hosting == request)
        {
            ready.Add(from);
        }
        else if (parts[1] == "go")
        {
            if (mine && hosting == request)
            {
                hosting = null;
                PlayMatch(id, parts[3]);
            }
            else if (accepted && from == host && invite == request)
            {
                invite = null;
                PlayMatch(id, parts[3]);
            }
        }
    }

    private void DrawGroup()
    {
        if (DateTime.UtcNow - groupAt > TimeSpan.FromSeconds(90))
            hosting = invite = null;

        if (hosting is { } h)
        {
            ImGui.Text($"Group: {h.Mod}");
            ImGui.Text($"Ready: {(ready.Count == 0 ? "nobody yet" : string.Join(", ", ready))}");
            if (ImGui.Button("Start")) PartySay($"go {h.Id} {h.Mod}");
            ImGui.SameLine();
            if (ImGui.Button("Cancel")) hosting = null;
        }

        if (invite is { } r)
        {
            ImGui.Text($"{host} invites you: {r.Mod}");
            if (accepted)
            {
                ImGui.Text("Waiting for start...");
            }
            else if (ImGui.Button("Accept"))
            {
                accepted = true;
                PartySay($"yes {r.Id} {r.Mod}");
            }
            ImGui.SameLine();
            if (ImGui.Button("Decline")) invite = null;
        }
    }
}
