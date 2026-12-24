using SheetStudio.Core.Model;
using SheetStudio.Core.ViewModels;

namespace SheetStudio.Core.Changes;

/// <summary>One line of the change list: what changes on which sheet, before and after.</summary>
public sealed record PlanLine(string Sheet, string Field, string Before, string After);

/// <summary>Spells out an <see cref="ApplyPlan"/> one value per line, sheet by sheet.</summary>
public static class PlanPreview
{
    public static IReadOnlyList<PlanLine> Lines(IReadOnlyList<SheetSnapshot> sheets, ApplyPlan plan)
    {
        var lines = new List<PlanLine>();
        var final = plan.Renumber.ToDictionary(r => r.UniqueId, r => r.Final);
        var edits = plan.Edits.ToDictionary(e => e.UniqueId);
        var deletes = plan.Deletes.ToHashSet();
        foreach (var s in sheets.OrderBy(s => s.Number, StringComparer.OrdinalIgnoreCase))
        {
            void Add(string field, string before, string after) => lines.Add(new PlanLine(s.Number, field, before, after));
            if (deletes.Contains(s.UniqueId)) { Add("Delete sheet", s.Title, "(deleted)"); continue; }
            if (final.TryGetValue(s.UniqueId, out var number)) Add("Number", s.Number, number);
            if (!edits.TryGetValue(s.UniqueId, out var e)) continue;
            if (e.NewTitle is not null) Add("Title", s.Title, e.NewTitle);
            if (e.NewTitleBlockType is not null) Add("Title block", s.TitleBlockType, e.NewTitleBlockType);
            if (e.InSheetList is bool shown) Add("Show in sheet list", s.InSheetList ? "Yes" : "No", shown ? "Yes" : "No");
            foreach (var (name, value) in e.NewParams ?? new Dictionary<string, string>())
                Add(name, s.Params.GetValueOrDefault(name, ""), value);
        }
        return lines;
    }

    public static string Summary(ApplyPlan plan)
    {
        static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
        var parts = new List<string>();
        if (plan.Renumber.Count > 0) parts.Add(Count(plan.Renumber.Count, "sheet") + " renumbered");
        if (plan.Edits.Count > 0) parts.Add(Count(plan.Edits.Count, "sheet") + " edited");
        if (plan.Deletes.Count > 0) parts.Add(Count(plan.Deletes.Count, "sheet") + " deleted");
        if (plan.Pages.Count > 0) parts.Add("page number updated on " + Count(plan.Pages.Count, "sheet"));
        return parts.Count == 0 ? "No sheet values change. Only the panel order or locks are saved." : string.Join(", ", parts) + ".";
    }
}
