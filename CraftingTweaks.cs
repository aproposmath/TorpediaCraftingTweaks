using System.Xml;
using System.Xml.Serialization;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using Torpedia;
using Torpedia.Ui;
using TorpediaML;

namespace CraftingTweaks;

public sealed class CraftingTweaksMod : ITorpediaMod
{
    internal static ModContext Mod = null!;

    public void OnLoad(ModContext context)
    {
        Mod = context;
        Patches.Apply(context, typeof(CraftingTweaksMod).Assembly);
    }
}

// The job list as the game saves it: the AllOtherTasks element of a ManufacturingDeviceData
static class QueueText
{
    const string Root = "AllOtherTasks";
    const int MaxCount = 100_000;

    static readonly XmlSerializer _serializer = new(typeof(List<ManufacturingTaskData>), new XmlRootAttribute(Root));

    public static string Write(ManufacturingDevice device)
    {
        List<ManufacturingTaskData> tasks = [];
        foreach (var task in device.AvailableManufacturingTasks)
        {
            var data = new ManufacturingTaskData();
            task.SerializeSave(ref data);
            tasks.Add(data);
        }
        var text = new StringWriter();
        using (var xml = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true }))
            _serializer.Serialize(xml, tasks, new XmlSerializerNamespaces([XmlQualifiedName.Empty]));
        return text.ToString();
    }

    // Null if the text holds no job list
    public static List<ManufacturingTaskData>? Read(string text)
    {
        try
        {
            using var xml = XmlReader.Create(new StringReader(text));
            return xml.ReadToFollowing(Root) ? (List<ManufacturingTaskData>?)_serializer.Deserialize(xml) : null;
        }
        catch (Exception e) when (e is XmlException or InvalidOperationException)
        {
            return null;
        }
    }

    // Replaces the queue with the jobs the device can make and returns their number. Without any, the queue stays.
    public static int Apply(ManufacturingDevice device, List<ManufacturingTaskData> jobs)
    {
        List<ManufacturingTask> tasks = [];
        foreach (var job in jobs)
        {
            if (job?.PrefabName == null || !device.Recipes.Contains(job.PrefabName) || !Enum.IsDefined(job.Mode))
                continue;
            var task = new ManufacturingTask
            {
                ManufacturingDevice = device,
                PrefabName = job.PrefabName,
                Mode = job.Mode,
                Count = Math.Clamp(job.Count, 1, MaxCount),
                IsActive = job.IsActive,
            };
            device.Normalise(task);
            task.StartCount = task.Count;
            tasks.Add(task);
        }
        if (tasks.Count == 0)
            return 0;
        if (device.CurrentManufacturingTask != null)
            device.StopCurrentTask("job list pasted");
        device.AvailableManufacturingTasks.Clear();
        device.AvailableManufacturingTasks.AddRange(tasks);
        return tasks.Count;
    }
}

static class QueueButtons
{
    public static void Draw(ManufacturingDevice device, in CraftingLayout layout, float2 origin, int listed)
    {
        float width = Math.Max(ButtonWidgets.ButtonWidth("Paste"), ButtonWidgets.ButtonWidth("Copy"));
        var pos = origin + new float2(layout.RowRight - 2f * width - layout.Spacing, layout.AddTaskTop(listed));
        ImGui.SetCursorPos(pos);
        if (ButtonWidgets.Button("copyQueue", "Copy", new float2(width, 0f), device.TaskCount > 0))
            Copy(device);
        TooltipWidgets.Tooltip("Copy the job list to the clipboard");
        ImGui.SetCursorPos(pos + new float2(width + layout.Spacing, 0f));
        if (ButtonWidgets.Button("pasteQueue", "Paste", new float2(width, 0f), device.Recipes.Length > 0))
            Paste(device);
        TooltipWidgets.Tooltip("Replace the job list with the one in the clipboard");
    }

    static void Copy(ManufacturingDevice device)
    {
        ImGui.SetClipboardText(QueueText.Write(device));
        Toasts.ShowText(ToastLevel.Info, $"Copied {device.TaskCount} job(s)");
    }

    static void Paste(ManufacturingDevice device)
    {
        if (QueueText.Read(ImGui.GetClipboardText().ToString()) is not { Count: > 0 } jobs)
        {
            Toasts.ShowText(ToastLevel.Warning, "No job list in the clipboard");
            return;
        }
        int pasted = QueueText.Apply(device, jobs);
        if (pasted == 0)
            Toasts.ShowText(ToastLevel.Warning, $"{device.DisplayName} can make none of the copied jobs");
        else if (pasted < jobs.Count)
            Toasts.ShowText(ToastLevel.Warning, $"Pasted {pasted} of {jobs.Count} jobs", $"{device.DisplayName} cannot make the others");
        else
            Toasts.ShowText(ToastLevel.Info, $"Pasted {pasted} job(s)");
    }
}

[HarmonyPatch(typeof(ManufacturingUi), nameof(ManufacturingUi.CreateWindow))]
static class ResizablePatch
{
    static void Postfix(IThingWindow __result) =>
        AccessTools.Field(typeof(HudWindow), nameof(HudWindow._resizable)).SetValue(__result, true);
}

// The game shows at most 4 rows, here as many as fit into the window
[HarmonyPatch(typeof(ManufacturingUi), nameof(ManufacturingUi.DrawBody))]
static class BodyPatch
{
    internal static float Height;

    static void Prefix() => Height = ImGui.GetContentRegionAvail().Y;
}

[HarmonyPatch(typeof(CraftingLayout), nameof(CraftingLayout.PaneHeight))]
static class PaneHeightPatch
{
    static void Postfix(ref CraftingLayout __instance, int rows, ref float __result)
    {
        float room = BodyPatch.Height - __instance.TableTop - __instance.Spacing - ImGui.GetFrameHeight();
        __result = Math.Max(__result, Math.Min(__instance.TitleRowHeight + rows * __instance.TableRowHeight, room));
    }
}

[HarmonyPatch(typeof(ManufacturingUi), nameof(ManufacturingUi.DrawAddTask))]
static class ButtonsPatch
{
    static void Postfix(ManufacturingDevice device, in CraftingLayout layout, float2 origin, int listed)
    {
        try
        {
            QueueButtons.Draw(device, in layout, origin, listed);
        }
        catch (Exception e)
        {
            CraftingTweaksMod.Mod.LogError(e.ToString());
        }
    }
}
