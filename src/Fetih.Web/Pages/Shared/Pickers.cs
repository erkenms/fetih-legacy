namespace Fetih.Web.Pages.Shared;

using Fetih.Web.Features.Catalogs;
using Fetih.Web.Features.Items;

public enum PickerKind { Item, Monster, Map }

public sealed record PickerField(PickerKind Kind, string Name, uint? Value);
public sealed record PickerOption(uint Value, string Label, string? Image);

public sealed class PickerSearch(ItemCatalog items, CatalogStore catalogs)
{
    public const int Limit = 20;

    public IEnumerable<PickerOption> Find(PickerKind kind, string? q)
    {
        q = q?.Trim() ?? "";
        uint.TryParse(q, out uint id);
        bool Match(uint value, string? name) =>
            q.Length == 0 || value == id || (name?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);

        return (kind switch
        {
            PickerKind.Item => items.Search(q, null, null, null, null, null, null, 1, Limit).Items
                .Select(i => new PickerOption(i.Id, $"{i.Name} #{i.Id}", i.Icon)),
            PickerKind.Monster => catalogs.Monsters.Where(m => m.InServer && Match(m.Id, m.Name))
                .Select(m => new PickerOption(m.Id, $"{m.Name} #{m.Id}", null)),
            PickerKind.Map => catalogs.Maps
                .Select(m => new PickerOption(m.Id, $"{m.Name ?? m.ServerName} #{m.Id}", null))
                .Where(o => Match(o.Value, o.Label)),
            _ => [],
        }).Take(Limit);
    }

    public string? LabelOf(PickerKind kind, uint? value) =>
        value == null ? null : this.Find(kind, value.ToString()).FirstOrDefault(o => o.Value == value)?.Label
            ?? $"#{value}";
}
