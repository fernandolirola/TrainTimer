using System;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.MovingPlatforms;
using EFT.UI;
using EFT.UI.BattleTimer;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using UnityEngine;

#pragma warning disable CS0618 // CustomTextMeshProUGUI is what the game declares the field as

namespace TrainTimer;

public enum Language
{
    English,
    Portuguese,
}

public enum Corner
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

public enum TrainPhase
{
    Unknown,
    Coming,
    Boarding,
    Gone,
}

/// <summary>
/// Shows how long until the armored train arrives and how long until it leaves: on the train's row of the
/// game's own extraction list, and optionally as a small line on screen.
/// </summary>
[BepInPlugin("com.zezinho.traintimer", "zezinho-TrainTimer", "1.1.0")]
[BepInDependency("com.sptushonka.core")]
public class Plugin : BasePlugin
{
    internal static ManualLogSource LogSource = null!;
    internal static ConfigEntry<bool> Enabled = null!;
    internal static ConfigEntry<Language> Lang = null!;
    internal static ConfigEntry<bool> InExtractionList = null!;
    internal static ConfigEntry<bool> Overlay = null!;
    internal static ConfigEntry<Corner> OverlayCorner = null!;
    internal static ConfigEntry<int> FontSize = null!;
    internal static ConfigEntry<KeyboardShortcut> ToggleKey = null!;


    public override void Load()
    {
        LogSource = Log;
        Enabled = Config.Bind("1. General", "Enabled", true, "Show the armored train times in raid.");
        Lang = Config.Bind("1. General", "Language", Language.English, "Language of the train texts.");
        InExtractionList = Config.Bind("2. Extraction List", "Show In Extraction List", true, "Show the train times on the train's row of the extraction list.");
        Overlay = Config.Bind("3. Overlay", "Show Overlay", false, "Also show the train time as a line on screen at all times.");
        OverlayCorner = Config.Bind("3. Overlay", "Corner", Corner.TopRight, "Screen corner for the overlay line.");
        FontSize = Config.Bind("3. Overlay", "Font Size", 18, new ConfigDescription("Size of the overlay text.", new AcceptableValueRange<int>(10, 40)));
        ToggleKey = Config.Bind("3. Overlay", "Toggle Key", new KeyboardShortcut(KeyCode.None), "Key to hide or show the overlay during the raid.");

        AddComponent<TrainOverlay>();
        foreach (var patch in new ModulePatch[] { new TimerTextPatch(), new TimerActivePatch(), new VisitedStatusPatch() })
        {
            try
            {
                patch.Enable();
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Extraction list times not applied: {ex.Message}");
            }
        }
    }
}

/// <summary>The optional line on screen.</summary>
public class TrainOverlay : MonoBehaviour
{
    private Locomotive? _train;
    private GameWorld? _world;
    private float _nextSearch;
    private bool _visible = true;
    private GUIStyle? _style;
    private string _text = "";

    public TrainOverlay(IntPtr pointer) : base(pointer)
    {
    }

    private void Update()
    {
        if (Plugin.ToggleKey.Value.IsDown()) _visible = !_visible;

        var world = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
        if (world != _world)
        {
            _world = world;
            _train = null;
            _nextSearch = 0f;
        }
        if (world == null || !Plugin.Enabled.Value || !Plugin.Overlay.Value)
        {
            _text = "";
            return;
        }
        // the train only exists on some maps, so look for it now and then instead of every frame
        if (_train == null && Time.time >= _nextSearch)
        {
            _nextSearch = Time.time + 5f;
            _train = FindObjectOfType<Locomotive>();
        }
        _text = _train == null ? "" : Schedule.Sentence(_train);
    }

    private void OnGUI()
    {
        if (!_visible || string.IsNullOrEmpty(_text)) return;
        _style ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        _style.fontSize = Plugin.FontSize.Value;

        var content = new GUIContent(_text);
        var size = _style.CalcSize(content);
        const float margin = 12f;
        var x = Plugin.OverlayCorner.Value is Corner.TopLeft or Corner.BottomLeft ? margin : Screen.width - size.x - margin;
        var y = Plugin.OverlayCorner.Value is Corner.TopLeft or Corner.TopRight ? margin : Screen.height - size.y - margin;
        var rect = new Rect(x, y, size.x, size.y);

        // dark outline keeps the text readable on bright snow and sky
        _style.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), content, _style);
        _style.normal.textColor = Color.white;
        GUI.Label(rect, content, _style);
    }
}

internal static class Schedule
{
    private static bool Pt => Plugin.Lang.Value == Language.Portuguese;

    /// <summary>
    /// The route starts at the depart time and each phase begins a fixed number of seconds later. Boarding ends when
    /// the train starts departing: that is when the exit begins its countdown for the players on board.
    /// </summary>
    public static TrainPhase Phase(Locomotive train, out TimeSpan left)
    {
        left = TimeSpan.Zero;
        var depart = train._depart.ToManaged();
        var timing = train._travelStateTiming;
        if (depart == default || timing == null || timing.Length <= (int)Locomotive.ETravelState.Departing) return TrainPhase.Unknown;

        var now = DateTimeExtensions.UtcNow.ToManaged();
        var arrives = depart.AddSeconds(timing[(int)Locomotive.ETravelState.Arrived]);
        var leaves = depart.AddSeconds(timing[(int)Locomotive.ETravelState.Departing]);
        if (now < arrives)
        {
            left = arrives - now;
            return TrainPhase.Coming;
        }
        if (now < leaves)
        {
            left = leaves - now;
            return TrainPhase.Boarding;
        }
        return TrainPhase.Gone;
    }

    public static string Sentence(Locomotive train) => Phase(train, out var left) switch
    {
        TrainPhase.Coming => (Pt ? "Trem blindado chega em " : "Armored train arrives in ") + Clock(left),
        TrainPhase.Boarding => (Pt ? "Trem blindado parte em " : "Armored train leaves in ") + Clock(left),
        TrainPhase.Gone => Pt ? "O trem blindado já partiu" : "The armored train has left",
        _ => "",
    };

    public static string Tag(TrainPhase phase) => phase switch
    {
        TrainPhase.Coming => Pt ? "chega em" : "arrives in",
        TrainPhase.Boarding => Pt ? "parte em" : "leaves in",
        TrainPhase.Gone => Pt ? "já partiu" : "has left",
        _ => "",
    };

    public static string Clock(TimeSpan left) =>
        left.TotalHours >= 1 ? $"{(int)left.TotalHours}:{left.Minutes:00}:{left.Seconds:00}" : $"{left.Minutes:00}:{left.Seconds:00}";
}

/// <summary>
/// The game lists the train exit with "??:??:??" until you reach it. On that row, the timer shows the time until
/// the train arrives or leaves, and the exit name says which of the two it is.
/// </summary>
internal static class ExtractionList
{
    public static Locomotive? TrainOf(ExitTimerPanel panel)
    {
        if (!Plugin.Enabled.Value || !Plugin.InExtractionList.Value) return null;
        var point = panel._point;
        if (point == null || !point.HasRequirements) return null;
        foreach (var requirement in point.Requirements)
            if (requirement is TrainRequirement train) return train.Locomotive;
        return null;
    }
}

public class TimerActivePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ExitTimerPanel), nameof(ExitTimerPanel.SetTimerTextActive));

    [PatchPostfix]
    public static void Postfix(ExitTimerPanel __instance)
    {
        if (ExtractionList.TrainOf(__instance) != null) __instance.TimerText.gameObject.SetActive(true);
    }
}

// once the exit is visited the game shows requirement tips and fence rep where the timer sits
public class VisitedStatusPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(ExitTimerPanel), nameof(ExitTimerPanel.UpdateVisitedStatus));

    [PatchPostfix]
    public static void Postfix(ExitTimerPanel __instance)
    {
        if (ExtractionList.TrainOf(__instance) == null) return;
        if (__instance._itemsObject != null) __instance._itemsObject.SetActive(false);
        if (__instance._discountStats != null) __instance._discountStats.SetActive(false);
    }
}

public class TimerTextPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(ExitTimerPanel), nameof(ExitTimerPanel.SetTimerText), [typeof(Il2CppSystem.TimeSpan)]);

    [PatchPostfix]
    public static void Postfix(ExitTimerPanel __instance)
    {
        try
        {
            if (ExtractionList.TrainOf(__instance) is not { } train) return;
            var phase = Schedule.Phase(train, out var left);
            if (phase == TrainPhase.Unknown) return;

            __instance.TimerText.gameObject.SetActive(true);
            __instance.TimerText.text = phase == TrainPhase.Gone ? "--:--" : Schedule.Clock(left);
            if (__instance._pointName is { } name)
                name.text = $"{__instance._point.Settings.Name.Localized()} ({Schedule.Tag(phase)})";
        }
        catch
        {
            // the list must keep working even if the train data is not there
        }
    }
}
