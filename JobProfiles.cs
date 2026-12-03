using Dalamud.Bindings.ImGui;
using Dalamud.Plugin.Services;
using Newtonsoft.Json;

namespace SayaBar;

/// <summary>
/// Configs par job. La config générale (SayaBar.json) sert pour tous les jobs. Ajouter un job crée une COPIE
/// de la config utilisée à ce moment-là, rangée dans pluginConfigs/SayaBar/jobs/&lt;id&gt;.json ; elle remplace la
/// générale seulement quand tu joues ce job. Changement de job détecté à chaque image.
/// </summary>
internal sealed class JobProfiles
{
    // Replace : Newtonsoft remplace les listes au lieu d'AJOUTER le contenu du fichier aux valeurs initiales.
    private static readonly JsonSerializerSettings Json = new()
    {
        ObjectCreationHandling = ObjectCreationHandling.Replace,
        Formatting = Formatting.Indented,
    };

    private readonly string dir;
    private readonly IDataManager data;
    private readonly IPluginLog log;
    private readonly SortedSet<uint> jobs = [];
    private readonly Dictionary<uint, Config> loaded = [];

    /// <summary>Job dont la config est utilisée ; 0 = config générale.</summary>
    internal uint ActiveJob { get; set; }
    /// <summary>Job joué en ce moment ; 0 = pas encore connu.</summary>
    internal uint CurrentJob { get; set; }
    internal IReadOnlyCollection<uint> Jobs => jobs;

    public JobProfiles(string dir, IDataManager data, IPluginLog log)
    {
        this.dir = dir;
        this.data = data;
        this.log = log;
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.GetFiles(dir, "*.json"))
            if (uint.TryParse(Path.GetFileNameWithoutExtension(f), out var id) && id != 0)
                jobs.Add(id);
    }

    private string FileOf(uint job) => Path.Combine(dir, $"{job}.json");

    internal bool Has(uint job) => jobs.Contains(job);

    /// <summary>La config de ce job, ou null s'il n'en a pas (ou si le fichier est illisible : la générale servira).</summary>
    internal Config? Get(uint job)
    {
        if (!jobs.Contains(job)) return null;
        if (loaded.TryGetValue(job, out var c)) return c;
        try
        {
            c = JsonConvert.DeserializeObject<Config>(File.ReadAllText(FileOf(job)), Json);
            if (c == null || c.Bars.Count == 0) throw new InvalidDataException("config vide");
            Plugin.Sanitize(c);
            loaded[job] = c;
            return c;
        }
        catch (Exception e)
        {
            log.Warning(e, "[SayaBar] config du job {0} illisible : config générale utilisée", Name(job));
            return null;
        }
    }

    /// <summary>Ajoute un job avec une copie de <paramref name="source"/> (aucun lien : modifier l'une ne touche pas l'autre).</summary>
    internal Config Add(uint job, Config source)
    {
        var copy = JsonConvert.DeserializeObject<Config>(JsonConvert.SerializeObject(source, Json), Json)!;
        Plugin.Sanitize(copy);
        jobs.Add(job);
        loaded[job] = copy;
        Save(job, copy);
        log.Information("[SayaBar] config ajoutée pour {0} (copie de la config utilisée)", Name(job));
        return copy;
    }

    internal void Remove(uint job)
    {
        jobs.Remove(job);
        loaded.Remove(job);
        try { File.Delete(FileOf(job)); }
        catch (Exception e) { log.Warning(e, "[SayaBar] suppression de la config de {0} impossible", Name(job)); }
        log.Information("[SayaBar] config de {0} supprimée : ce job reprend la config générale", Name(job));
    }

    internal void Save(uint job, Config c)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var tmp = FileOf(job) + ".tmp";
            File.WriteAllText(tmp, JsonConvert.SerializeObject(c, Json));
            File.Move(tmp, FileOf(job), true);   // jamais de fichier à moitié écrit
        }
        catch (Exception e) { log.Warning(e, "[SayaBar] sauvegarde de la config de {0} impossible", Name(job)); }
    }

    /// <summary>Nom du job dans la langue du jeu, avec une majuscule (« Mage blanc »).</summary>
    internal string Name(uint job)
    {
        var row = data.GetExcelSheet<Lumina.Excel.Sheets.ClassJob>().GetRowOrDefault(job);
        var n = row?.Name.ExtractText() ?? "";
        return n.Length == 0 ? $"#{job}" : char.ToUpperInvariant(n[0]) + n[1..];
    }

    // ---------- Sélecteur en haut du menu ----------

    private bool confirmRemove;

    /// <summary>
    /// « Config éditée : [Générale / Faucheur / …] [+ Copier pour Faucheur] [Supprimer] ».
    /// Renvoie l'action choisie ; c'est le plugin qui l'applique.
    /// </summary>
    internal (uint? edit, uint add, uint remove) DrawSelector()
    {
        uint? edit = null;
        uint add = 0, remove = 0;
        string Label(uint j) => (j == 0 ? Loc.T("Générale") : Name(j)) + (j != 0 && j == CurrentJob ? Loc.T("  ← en jeu") : "");

        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Loc.T("Config éditée :"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220 * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
        if (ImGui.BeginCombo("##jobEdit", Label(ActiveJob)))
        {
            if (ImGui.Selectable(Label(0) + "##job0", ActiveJob == 0)) edit = 0;
            foreach (var j in jobs.OrderBy(Name, StringComparer.CurrentCulture).ToList())
                if (ImGui.Selectable($"{Label(j)}##job{j}", ActiveJob == j)) edit = j;
            ImGui.EndCombo();
        }
        if (CurrentJob != 0 && !jobs.Contains(CurrentJob))
        {
            ImGui.SameLine();
            if (ImGui.Button(Loc.F("+ Copier pour {0}", Name(CurrentJob)) + "##jobAdd")) add = CurrentJob;
        }
        if (ActiveJob != 0)
        {
            ImGui.SameLine();
            if (!confirmRemove)
            {
                if (ImGui.Button(Loc.T("Supprimer") + "##jobDel")) confirmRemove = true;
            }
            else
            {
                ImGui.TextColored(new System.Numerics.Vector4(1f, 0.55f, 0.4f, 1f), Loc.F("Supprimer la config de {0} ?", Name(ActiveJob)));
                ImGui.SameLine();
                if (ImGui.Button(Loc.T("Oui") + "##jobYes")) { remove = ActiveJob; confirmRemove = false; }
                ImGui.SameLine();
                if (ImGui.Button(Loc.T("Non") + "##jobNo")) confirmRemove = false;
            }
        }
        else confirmRemove = false;
        ImGui.TextDisabled(ActiveJob == 0
            ? Loc.T("Config de base : sert pour tous les jobs qui n'ont pas la leur.")
            : Loc.F("Tout le menu ci-dessous règle la config de {0}. Sans config, un job prend la config de base.", Name(ActiveJob)));
        return (edit, add, remove);
    }
}

internal static partial class Loc
{
    private static readonly Dictionary<string, (string en, string ja, string de)> JobTexts = new()
    {
        ["Config éditée :"] = ("Editing config:", "編集中の設定:", "Bearbeitete Konfiguration:"),
        ["Générale"] = ("General", "共通", "Allgemein"),
        ["  ← en jeu"] = ("  ← playing", "  ← プレイ中", "  ← im Spiel"),
        ["+ Copier pour {0}"] = ("+ Copy for {0}", "+ {0}用にコピー", "+ Kopie für {0}"),
        ["Supprimer"] = ("Delete", "削除", "Löschen"),
        ["Supprimer la config de {0} ?"] = ("Delete the {0} config?", "{0}の設定を削除しますか？", "Konfiguration für {0} löschen?"),
        ["Oui"] = ("Yes", "はい", "Ja"),
        ["Non"] = ("No", "いいえ", "Nein"),
        ["Config de base : sert pour tous les jobs qui n'ont pas la leur."] =
            ("Base config: used for every job that has none of its own.", "基本設定：専用設定のないすべてのジョブで使います。", "Basiskonfiguration: gilt für jeden Job ohne eigene."),
        ["Tout le menu ci-dessous règle la config de {0}. Sans config, un job prend la config de base."] =
            ("Everything below sets the {0} config. A job without its own config uses the base config.",
             "以下のメニューはすべて{0}の設定です。専用設定のないジョブは基本設定を使います。",
             "Alles unten gilt für die Konfiguration von {0}. Ein Job ohne eigene nutzt die Basiskonfiguration."),
    };
}
