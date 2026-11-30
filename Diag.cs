using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Plugin.Services;

namespace SayaBar;

// Mouchard en lecture seule : chaque message d'erreur rouge du jeu (sort refusé, cible invalide…) est noté dans le
// journal de Dalamud avec l'état de Maj/Ctrl/Alt vu par le jeu et la cible. Il ne modifie et ne bloque rien.
internal sealed class Diag : IDisposable
{
    private readonly IToastGui toasts;
    private readonly IKeyState keys;
    private readonly ITargetManager targets;
    private readonly IPluginLog log;
    private readonly ICondition condition;
    private string lastText = "";
    private DateTime lastAt;

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);

    /// <summary>Mode précis : en combat, mesure toutes les 100 ms avec l'état des touches vu par Wine. Rien hors combat.</summary>
    internal static bool Full;   // false par défaut : pas de mesure toutes les 100 ms chez les autres joueurs

    private readonly string statePath;
    private readonly IClientState clientState;
    private int lastStateMask = -1;
    private uint lastTerritory;

    public Diag(IToastGui toasts, IKeyState keys, ITargetManager targets, IPluginLog log, ICondition condition,
        IClientState clientState, string statePath)
    {
        this.clientState = clientState;
        this.statePath = statePath;
        this.toasts = toasts;
        this.keys = keys;
        this.targets = targets;
        this.log = log;
        this.condition = condition;
        toasts.ErrorToast += OnErrorToast;
    }

    public void Dispose() => toasts.ErrorToast -= OnErrorToast;

    private string Modifiers()
    {
        string State(VirtualKey key) => keys.IsVirtualKeyValid(key) && keys[key] ? "ENFONCÉE" : "-";
        return $"Maj {State(VirtualKey.SHIFT)} · Ctrl {State(VirtualKey.CONTROL)} · Alt {State(VirtualKey.MENU)}";
    }

    // En combat, une mesure par seconde ; une ligne SEULEMENT quand l'état change. Hors combat : une comparaison
    // d'horloge par image. Appelé depuis le dessin (thread UI).
    private long nextSample;
    private int lastMask = -1;

    internal void Sample()
    {
        var now = Environment.TickCount64;
        if (now < nextSample)
            return;
        nextSample = now + (Full ? 100 : 1000);
        WriteState();
        try
        {
            if (!condition[ConditionFlag.InCombat])
            {
                lastMask = -1;
                return;
            }
            var io = ImGui.GetIO();
            GetWindowThreadProcessId(GetForegroundWindow(), out var owner);
            bool Down(VirtualKey key) => keys.IsVirtualKeyValid(key) && keys[key];
            var mask = (io.WantTextInput ? 1 : 0) | (io.WantCaptureKeyboard ? 2 : 0) | (Down(VirtualKey.SHIFT) ? 4 : 0)
                       | (Down(VirtualKey.CONTROL) ? 8 : 0) | (Down(VirtualKey.MENU) ? 16 : 0)
                       | (owner == (uint)Environment.ProcessId ? 0 : 32);
            bool Physical(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
            if (Full)
                mask |= (Physical(0x10) ? 64 : 0) | (Physical(0x11) ? 128 : 0) | (Physical(0x12) ? 256 : 0);
            if (mask == lastMask)
                return;
            lastMask = mask;
            var physical = Full
                ? $" | CLAVIER RÉEL : Maj {((mask & 64) != 0 ? "ENFONCÉE" : "-")} · Ctrl {((mask & 128) != 0 ? "ENFONCÉE" : "-")} · Alt {((mask & 256) != 0 ? "ENFONCÉE" : "-")}"
                : "";
            log.Info($"[SayaBar] combat : clavier pris par une saisie ImGui : {((mask & 1) != 0 ? "OUI" : "non")} · capture ImGui : {((mask & 2) != 0 ? "oui" : "non")} | JEU : {Modifiers()}{physical} | jeu au premier plan : {((mask & 32) != 0 ? "NON" : "oui")}");
        }
        catch (Exception e)
        {
            log.Warning(e, "[SayaBar] mouchard combat");
        }
    }

    // État lisible de l'extérieur (instance, combat, zone), écrit seulement quand il change : permet de savoir si
    // un rechargement de plugin peut gêner (en instance) sans avoir à le demander.
    private void WriteState()
    {
        try
        {
            var instance = condition[ConditionFlag.BoundByDuty] || condition[ConditionFlag.BoundByDuty56] || condition[ConditionFlag.BoundByDuty95];
            var combat = condition[ConditionFlag.InCombat];
            var territory = clientState.TerritoryType;
            var mask = (instance ? 1 : 0) | (combat ? 2 : 0) | (clientState.IsLoggedIn ? 4 : 0);
            if (mask == lastStateMask && territory == lastTerritory)
                return;
            lastStateMask = mask;
            lastTerritory = territory;
            var json = $"{{\"instance\": {(instance ? "true" : "false")}, \"combat\": {(combat ? "true" : "false")}, \"connecte\": {(clientState.IsLoggedIn ? "true" : "false")}, \"territoire\": {territory}, \"depuis\": \"{DateTime.Now:yyyy-MM-ddTHH:mm:ss}\"}}";
            var temporary = statePath + ".tmp";
            File.WriteAllText(temporary, json);
            File.Move(temporary, statePath, true);
        }
        catch (Exception e)
        {
            log.Warning(e, "[SayaBar] état");
        }
    }

    private void OnErrorToast(ref SeString message, ref bool isHandled)
    {
        try
        {
            var text = message.TextValue;
            var now = DateTime.Now;
            if (text == lastText && (now - lastAt).TotalSeconds < 1)
                return;   // même message répété : une ligne par seconde suffit
            lastText = text;
            lastAt = now;
            log.Info($"[SayaBar] erreur jeu : « {text} » | {Modifiers()} | cible : {targets.Target?.Name.TextValue ?? "aucune"}");
        }
        catch (Exception e)
        {
            log.Warning(e, "[SayaBar] mouchard");
        }
    }
}
