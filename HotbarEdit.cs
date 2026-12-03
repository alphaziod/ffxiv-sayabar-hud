using System.Numerics;
using System.Runtime.InteropServices;
using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using SlotType = FFXIVClientStructs.FFXIV.Client.UI.Misc.RaptureHotbarModule.HotbarSlotType;

namespace SayaBar;

// Glisser-déposer dans les barres, comme sur les barres natives (que SayaBar recopie) :
// - depuis le jeu (Actions et traits, inventaire, macros, emotes, montures…) vers une case, verrouillé ou non ;
// - en mode édition, d'une case à l'autre (échange) ; lâchée hors des barres, l'icône est retirée.
// Toute écriture passe par la barre native (SetAndSaveSlot) : le jeu enregistre comme d'habitude.
public sealed unsafe partial class Plugin
{
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);

    private (uint bar, uint slot)? hoverCell;                       // case sous la souris à la dernière image
    private (uint bar, uint slot, uint icon)? slotDrag;             // case qu'on glisse en mode édition
    private readonly List<(Vector2 min, Vector2 max)> barRects = [];
    private readonly Queue<System.Action> hotbarOps = new();
    private bool mouseWasDown;
    internal bool GameDragging { get; private set; }

    // Appelé depuis DrawSlot pour chaque case dessinée.
    private void TrackSlot(ImDrawListPtr dl, uint barIdx, uint slotIdx, Vector2 p0, Vector2 p1, bool unlocked,
        bool filled, uint iconId, string id)
    {
        var over = !MouseOverGameWindow && ImGui.IsMouseHoveringRect(p0, p1, false);
        if (over) hoverCell = (barIdx, slotIdx);
        if (unlocked && filled)   // case vide : pas de bouton, on peut toujours déplacer la barre en la prenant là
        {
            ImGui.SetCursorScreenPos(p0);
            ImGui.InvisibleButton($"##e{id}", p1 - p0);
            if (slotDrag == null && ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 4f))
                slotDrag = (barIdx, slotIdx, iconId);
        }
        var dropping = GameDragging || (slotDrag is { } d && (d.bar, d.slot) != (barIdx, slotIdx));
        if (over && dropping)
            dl.AddRect(p0 - new Vector2(2), p1 + new Vector2(2), 0xFF40D8FFu, 4f, ImDrawFlags.None, 3f);
    }

    // Début de Draw : remise à zéro de ce qui est recalculé à chaque image.
    private void BeginHotbarFrame()
    {
        hoverCell = null;
        barRects.Clear();
        var stage = AtkStage.Instance();
        GameDragging = stage != null && stage->DragDropManager.IsDragging;
    }

    // Fin de Draw : icône qui suit la souris, puis dépôt au relâchement.
    private void EndHotbarFrame()
    {
        if (slotDrag is not { } d) return;
        if (d.icon != 0 && textures.TryGetFromGameIcon(new Dalamud.Interface.Textures.GameIconLookup(d.icon, false, true), out var tex))
        {
            var s = new Vector2(40 * Style.Global);
            var m = ImGui.GetMousePos();
            ImGui.GetForegroundDrawList().AddImage(tex.GetWrapOrEmpty().Handle, m - s / 2, m + s / 2, Vector2.Zero, Vector2.One, 0xC0FFFFFF);
        }
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return;
        slotDrag = null;
        var from = (d.bar, d.slot);
        if (hoverCell is { } to)
        {
            if (to != from) hotbarOps.Enqueue(() => SwapSlots(from, to));
            return;
        }
        var m2 = ImGui.GetMousePos();
        if (!barRects.Any(r => m2.X >= r.min.X && m2.X <= r.max.X && m2.Y >= r.min.Y && m2.Y <= r.max.Y))
            hotbarOps.Enqueue(() => ClearSlot(from));
    }

    // Thread du jeu (OnUpdate), avant que le jeu ne traite le relâchement du bouton : on prend le dépôt pour nous
    // et on annule le glisser du jeu (sinon un objet lâché « dans le vide » ouvre la question « Jeter ? »).
    private void UpdateHotbarEdits()
    {
        while (hotbarOps.TryDequeue(out var op)) op();

        var down = (GetAsyncKeyState(0x01) & 0x8000) != 0;
        var pressed = down && !mouseWasDown;
        var released = !down && mouseWasDown;
        mouseWasDown = down;

        var stage = AtkStage.Instance();
        if (stage == null) return;
        ref var dd = ref stage->DragDropManager;
        if (!dd.IsDragging || dd.DragDrop1 == null) return;
        if (!(dd.ReclickToDrop ? pressed : released)) return;
        if (hoverCell is not { } cell) return;

        var type = dd.DragDrop1->DragDropType;
        var pl = dd.DragDrop1->GetPayloadContainer();
        var i1 = pl != null ? pl->Int1 : 0;
        var i2 = pl != null ? pl->Int2 : 0;
        var ok = ToHotbar(type, i1, i2, out var st, out var cid);
        log.Info($"[SayaBar] dépôt du jeu : type {type} ({(int)type}) Int1 {i1} Int2 {i2} ref {dd.DragDrop1->DragDropReferenceIndex}"
                 + $" mgr {dd.PayloadContainer.Int1}/{dd.PayloadContainer.Int2} → {(ok ? $"{st} {cid}" : "non pris en charge")}"
                 + $" sur barre {cell.bar + 1} case {cell.slot + 1}");
        if (!ok) return;
        var hb = RaptureHotbarModule.Instance();
        if (hb == null || !hb->ModuleReady) return;
        hb->SetAndSaveSlot(cell.bar, cell.slot, st, cid, false, false);
        dd.CancelDragDrop(false, true);
    }

    // Type de glisser du jeu → type de case de barre. L'identifiant est dans Int2 (vérifié par le journal ci-dessus).
    private static bool ToHotbar(DragDropType type, int i1, int i2, out SlotType st, out uint id)
    {
        id = (uint)i2;
        st = type switch
        {
            DragDropType.Action or DragDropType.AOZNotebook_Action => SlotType.Action,
            DragDropType.CraftingAction => SlotType.CraftAction,
            DragDropType.GeneralAction => SlotType.GeneralAction,
            DragDropType.Emote => SlotType.Emote,
            DragDropType.MainCommand => SlotType.MainCommand,
            DragDropType.Companion => SlotType.Companion,
            DragDropType.Mount => SlotType.Mount,
            DragDropType.PetAction => SlotType.PetAction,
            DragDropType.BuddyAction => SlotType.BuddyAction,
            DragDropType.GearSet => SlotType.GearSet,
            DragDropType.ExtraCommand => SlotType.ExtraCommand,
            DragDropType.Ornament => SlotType.Ornament,
            DragDropType.Glasses => SlotType.Glasses,
            DragDropType.McGuffin => SlotType.McGuffin,
            DragDropType.Perform => SlotType.PerformanceInstrument,
            DragDropType.BgcArmyAction => SlotType.BgcArmyAction,
            DragDropType.QuickPanel => SlotType.QuickPanel,
            DragDropType.Recipe => SlotType.Recipe,
            DragDropType.EventItem => SlotType.EventItem,
            DragDropType.Macro => SlotType.Macro,
            DragDropType.Item or DragDropType.Inventory_Item or DragDropType.Inventory_Crystal => SlotType.Item,
            _ => SlotType.Empty,
        };
        if (st == SlotType.Macro) id = (uint)((i1 << 8) | (i2 & 0xFF));        // macro : jeu (0 perso, 1 partagé) + numéro
        if (st == SlotType.Item && type != DragDropType.Item)
        {
            // inventaire : Int1 = sac, Int2 = emplacement → id de l'objet (+1 000 000 si HQ)
            var inv = InventoryManager.Instance();
            var c = inv != null ? inv->GetInventoryContainer((InventoryType)i1) : null;
            var it = c != null ? c->GetInventorySlot(i2) : null;
            if (it == null || it->GetBaseItemId() == 0) return false;
            id = it->GetBaseItemId() + (it->IsHighQuality() ? 1_000_000u : 0u);
        }
        return st != SlotType.Empty && id != 0;
    }

    private void SwapSlots((uint bar, uint slot) a, (uint bar, uint slot) b)
    {
        var hb = RaptureHotbarModule.Instance();
        if (hb == null || !hb->ModuleReady) return;
        var sa = hb->GetSlotById(a.bar, a.slot);
        var sb = hb->GetSlotById(b.bar, b.slot);
        if (sa == null || sb == null) return;
        var (ta, ia) = (sa->CommandType, sa->CommandId);
        var (tb, ib) = (sb->CommandType, sb->CommandId);
        hb->SetAndSaveSlot(b.bar, b.slot, ta, ia, false, false);
        hb->SetAndSaveSlot(a.bar, a.slot, tb, ib, false, false);
        log.Info($"[SayaBar] échange barre {a.bar + 1}:{a.slot + 1} ↔ {b.bar + 1}:{b.slot + 1} ({ta} {ia} / {tb} {ib})");
    }

    private void ClearSlot((uint bar, uint slot) a)
    {
        var hb = RaptureHotbarModule.Instance();
        if (hb == null || !hb->ModuleReady) return;
        hb->SetAndSaveSlot(a.bar, a.slot, SlotType.Empty, 0, false, false);
        log.Info($"[SayaBar] case retirée barre {a.bar + 1}:{a.slot + 1}");
    }
}
