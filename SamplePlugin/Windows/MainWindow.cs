using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;
using Penumbra.Api.IpcSubscribers;

namespace SamplePlugin.Windows;

public partial class MainWindow : Window, IDisposable
{
    private string search = "";
    private List<(string Folder, string Mod, string Emote, ushort Id)>? entries;

    private readonly List<(string Folder, string Mod, string Emote, ushort Id, int Seconds)> queue = new();
    private int seconds = 15;
    private int currentSeconds;
    private bool queueRunning;
    private long nextAt;

    private (Guid Collection, string Folder)? active;
    private int oldPriority;
    private ushort pending;
    private long playAt;
    private Vector3 startPos;

    public MainWindow(Plugin plugin, string goatImagePath)
        : base("Emote Menu##EmoteMenu")
    {
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(375, 330),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
        InitGroup();
    }

    public void Dispose()
    {
        DisposeGroup();
        StopAll();
    }

    private void LoadMods()
    {
        entries = new();
        try
        {
            var emotes = Plugin.DataManager.GetExcelSheet<Emote>()
                .Where(e => e.Name.ToString().Length > 0)
                .ToList();
            var changes = new GetChangedItems(Plugin.PluginInterface);

            foreach (var (folder, modName) in new GetModList(Plugin.PluginInterface).Invoke())
            {
                var items = changes.Invoke(folder, modName);
                foreach (var emote in emotes)
                {
                    var name = emote.Name.ToString();
                    if (items.ContainsKey($"Emote: {name}"))
                        entries.Add((folder, modName, name, (ushort)emote.RowId));
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Error(ex, "Loading Penumbra mods failed");
        }
    }

    private unsafe void Play(string folder, ushort id)
    {
        var player = Control.GetLocalPlayer();
        if (player == null)
            return;

        DisableActive();

        var collection = new GetCollectionForObject(Plugin.PluginInterface)
            .Invoke(0).EffectiveCollection;

        var (_, settings) = new GetCurrentModSettings(Plugin.PluginInterface)
            .Invoke(collection.Id, folder);
        oldPriority = settings?.Item2 ?? 0;

        var result = new TrySetMod(Plugin.PluginInterface)
            .Invoke(collection.Id, folder, true);
        new TrySetModPriority(Plugin.PluginInterface)
            .Invoke(collection.Id, folder, 999999);
        Plugin.Log.Information($"Enable {folder} in {collection.Name}: {result}");
        ApplyRole(collection.Id, folder);
        new RedrawObject(Plugin.PluginInterface).Invoke(0);

        active = (collection.Id, folder);
        startPos = player->Position;
        pending = id;
        playAt = Environment.TickCount64 + 1500;
    }

    private void PlayNext()
    {
        if (queue.Count == 0)
        {
            StopAll();
            return;
        }

        var next = queue[0];
        queue.RemoveAt(0);
        currentSeconds = next.Seconds;
        queueRunning = true;
        Play(next.Folder, next.Id);
    }

    private void StopAll()
    {
        queueRunning = false;
        DisableActive();
    }

    private void DisableActive()
    {
        if (active is { } a)
        {
            new TrySetModPriority(Plugin.PluginInterface)
                .Invoke(a.Collection, a.Folder, oldPriority);
            new TrySetMod(Plugin.PluginInterface)
                .Invoke(a.Collection, a.Folder, false);
        }
        active = null;
        pending = 0;
    }

    public override unsafe void Update()
    {
        if (active == null)
            return;

        var player = Control.GetLocalPlayer();
        if (player == null || Vector3.Distance(startPos, player->Position) > 0.1f)
        {
            StopAll();
            return;
        }

        if (pending != 0 && Environment.TickCount64 >= playAt)
        {
            AgentEmote.Instance()->ExecuteEmote(pending);
            pending = 0;
            nextAt = Environment.TickCount64 + currentSeconds * 1000L;
        }
        else if (queueRunning && pending == 0 && Environment.TickCount64 >= nextAt)
        {
            PlayNext();
        }
    }

    public override unsafe void Draw()
    {
        if (entries == null || ImGui.Button("Refresh"))
            LoadMods();

        DrawGroup();
        DrawRole();
        if (ImGui.Button("Play queue / Skip"))
            PlayNext();
        ImGui.SameLine();
        if (ImGui.Button("Stop"))
            StopAll();
        ImGui.SameLine();
        if (ImGui.Button("Clear queue"))
            queue.Clear();

        ImGui.SliderInt("Seconds", ref seconds, 3, 120);

        for (var i = 0; i < queue.Count; i++)
        {
            var q = queue[i];
            if (ImGui.SmallButton($"X##queue{i}"))
            {
                queue.RemoveAt(i);
                break;
            }
            ImGui.SameLine();
            ImGui.Text($"{i + 1}. {q.Emote} - {q.Mod} ({q.Seconds}s)");
        }

        ImGui.Separator();
        ImGui.InputText("Search", ref search, 64);

        foreach (var (folder, mod, emote, id) in entries!)
        {
            if (!$"{mod} {emote}".Contains(search, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!UIState.Instance()->IsEmoteUnlocked(id))
                continue;

            if (ImGui.SmallButton($"+##{folder}{id}"))
                queue.Add((folder, mod, emote, id, seconds));
            ImGui.SameLine();
            if (ImGui.SmallButton($"Group##{folder}{id}"))
                Invite(id, mod);
            ImGui.SameLine();
            if (ImGui.Selectable($"{emote} - {mod}##{folder}{id}"))
            {
                queueRunning = false;
                Play(folder, id);
            }
        }
    }
}
