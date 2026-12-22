using Brutal.ImGuiApi;
using Brutal.Numerics;
using CraftingTweaks;
using HarmonyLib;
using Torpedia;
using Torpedia.Ui;
using TorpediaML;

[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("Torpedia")]
[assembly: System.Runtime.CompilerServices.IgnoresAccessChecksTo("CraftingTweaks")]

namespace CraftingTweaksProbe;

// Quick starts a new game, opens a crafting device with 10 jobs, drags the window's corner and clicks Copy and Paste
// (xdotool through run.sh). Checks the window size, the visible rows and the pasted queue.
public sealed class ProbeMod : ITorpediaMod
{
    internal static ModContext Ctx = null!;

    public void OnLoad(ModContext context)
    {
        Ctx = context;
        context.Harmony.PatchAll(typeof(ProbeMod).Assembly);
    }

    internal static void Log(string s) => Ctx.Log("probe: " + s);

    internal static void Command(string line) => File.AppendAllText(Path.Combine(Ctx.ModDirectory, "cmd"), line + "\n");

    internal static void Done() => File.WriteAllText(Path.Combine(Ctx.ModDirectory, "done"), "");
}

[HarmonyPatch(typeof(MainMenuUi), nameof(MainMenuUi.Draw))]
static class AutoStart
{
    static int _frames;
    internal static bool Done;

    static void Postfix()
    {
        if (!Done && ++_frames == 120)
        {
            Done = true;
            Torpedia.App.LaunchSequencer.TryQuickStart(automated: true);
        }
    }
}

[HarmonyPatch(typeof(ModsChangedPopup), nameof(ModsChangedPopup.OpenIfChanged))]
static class SkipModsChanged
{
    static bool Prefix(ref bool __result)
    {
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(QueueButtons), nameof(QueueButtons.Draw))]
static class Buttons
{
    internal static float2 Copy, Paste;
    internal static float Pane, Vanilla;

    static void Postfix(in CraftingLayout layout, int listed)
    {
        float2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        Paste = (min + max) * 0.5f;
        Copy = Paste - new float2(max.X - min.X + layout.Spacing, 0f);
        Pane = layout.PaneHeight(listed);
        Vanilla = layout.TitleRowHeight + Math.Min(listed, 4) * layout.TableRowHeight;
    }
}

[HarmonyPatch(typeof(TopBarUi), nameof(TopBarUi.Draw))]
static class Driver
{
    static int _phase, _failures;
    static double _at;
    static ManufacturingDevice _device = null!;
    static float2 _size;
    static string _queue = "";

    static HudWindow Window => (HudWindow)(object)ManufacturingUi._window!;

    static void Check(bool ok, string what)
    {
        ProbeMod.Log((ok ? "ok   " : "FAIL ") + what);
        if (!ok)
            _failures++;
    }

    static string Queue() => string.Join(", ", Enumerable.Range(0, _device.TaskCount).Select(_device.ReadTask)
        .Select(t => $"{t.PrefabName}/{t.Mode}/{t.Count}/{t.IsActive}"));

    static void Click(float2 at) => ProbeMod.Command($"mousemove {(int)at.X} {(int)at.Y} sleep 0.3 mousedown 1 sleep 0.2 mouseup 1");

    static void Postfix()
    {
        try
        {
            Step();
        }
        catch (Exception e)
        {
            ProbeMod.Ctx.LogError("probe: " + e);
            _phase = 99;
            ProbeMod.Done();
        }
    }

    static void Step()
    {
        if (!AutoStart.Done || !GameManager.IsInPlay || GameManager.PlayerGridBase is not { } v || !v)
            return;
        double now = GameTime.UnscaledElapsedTime;
        if (_phase == 99 || (_phase > 0 && now - _at < 2.5))
            return;
        _at = now;
        switch (_phase++)
        {
            case 0:
                Torpedia.App.GameBoot.Defs.TryFind<ThingDef>("Fabricator", out ThingDef? def);
                _device = (ManufacturingDevice)ThingCreator.CreateInstantly(v, v.Crew[0].LocalGridCoord, (StructureDef)def!, 0f, new float2(1f));
                ProbeMod.Log($"{_device.DefId} with {_device.Recipes.Length} recipes");
                for (int i = 0; i < 10; i++)
                {
                    _device.AddTask();
                    int id = _device.ReadTask(0).TaskId;
                    _device.SetRecipe(id, i % _device.Recipes.Length);
                    _device.SetMode(id, (ManufacturingMode)(i % 3));
                    _device.SetCount(id, i + 1);
                    _device.SetActive(id, i % 2 == 0);
                }
                CursorManager.Instance.SelectStructure(_device);
                break;
            case 1:
                // The copied settings may have the left dock collapsed
                if (Window.OuterPosition.X < 0f)
                    ProbeMod.Command("mousemove 21 86 sleep 0.3 mousedown 1 sleep 0.2 mouseup 1");
                break;
            case 2:
                _size = Window.OuterSize;
                Check(Math.Abs(Buttons.Pane - Buttons.Vanilla) < 1f, $"default size {_size} shows 4 rows");
                ProbeMod.Command("shot default");
                var corner = Window.OuterPosition + _size - new float2(3f, 3f);
                ProbeMod.Command($"mousemove {(int)corner.X} {(int)corner.Y} sleep 0.3 mousedown 1 sleep 0.2 mousemove_relative 60 60 sleep 0.2 mousemove_relative 60 90 sleep 0.3 mouseup 1");
                break;
            case 3:
                var grown = Window.OuterSize - _size;
                Check(grown.X > 50f && grown.Y > 50f, $"window grew by {grown}");
                Check(Buttons.Pane > Buttons.Vanilla + 50f, $"table height {Buttons.Vanilla} -> {Buttons.Pane}");
                ProbeMod.Command("shot resized");
                _queue = Queue();
                Click(Buttons.Copy);
                break;
            case 4:
                ProbeMod.Log(ImGui.GetClipboardText().ToString());
                while (_device.TaskCount > 0)
                    _device.RemoveTask(_device.ReadTask(0).TaskId);
                _device.AddTask();
                break;
            case 5:
                Click(Buttons.Paste);
                break;
            case 6:
                Check(Queue() == _queue, $"pasted queue {Queue()}");
                Check(Enumerable.Range(0, _device.TaskCount).Select(i => _device.ReadTask(i).TaskId).Distinct().Count() == 10, "task ids are unique");
                ProbeMod.Command("shot pasted");
                ImGui.SetClipboardText("<not a job list");
                Click(Buttons.Paste);
                break;
            case 7:
                Check(Queue() == _queue, "other clipboard text leaves the queue");
                var jobs = QueueText.Read("<a><AllOtherTasks><ManufacturingTaskData><PrefabName>NoSuchThing</PrefabName></ManufacturingTaskData></AllOtherTasks></a>");
                Check(jobs is { Count: 1 } && QueueText.Apply(_device, jobs) == 0 && Queue() == _queue, "unknown recipe leaves the queue");
                Check(QueueText.Read("") == null, "empty text");
                ProbeMod.Command("shot refused");
                break;
            case 8:
                ProbeMod.Log(_failures == 0 ? "PASS" : $"{_failures} failure(s)");
                _phase = 99;
                ProbeMod.Done();
                break;
        }
    }
}
