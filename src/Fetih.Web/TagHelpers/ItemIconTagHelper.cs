namespace Fetih.Web.TagHelpers;

using System.Globalization;
using System.Net;
using System.Text;
using Fetih.Web.Features.Characters;
using Fetih.Web.Features.Items;
using Fetih.Web.Pages.Shared;
using Microsoft.AspNetCore.Razor.TagHelpers;

// <item-icon item="1088000" />: the item's icon, with its name and stats in a tooltip on hover.
// <item-icon entry="@item" />: a character's item, with its plus, bless, sockets and durability.
// Labels are the client's (StrRes.ini 10076-10118), in its order, the quality under the name.
public class ItemIconTagHelper(ItemCatalog catalog) : TagHelper
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public uint Item { get; set; }

    public CharacterItemEntry? Entry { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        uint typeId = this.Entry?.TypeId ?? this.Item;
        var entry = this.Entry;
        output.TagName = "span";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "item-icon");
        if (!catalog.TryGet(typeId, out var item) || item == null)
        {
            output.Content.SetHtmlContent(
                $"<img src=\"/assets/icons/items/default.png\" alt=\"\"><span class=\"tip\">#{typeId}</span>");
            return;
        }
        string color = ItemLabels.QualityColor(item.Quality);
        string name = item.Name + (entry?.Plus > 0 ? $"(+{entry.Plus})" : "");
        var tip = new StringBuilder($"<span style=\"color:{color}\">{WebUtility.HtmlEncode(name)}</span>");
        void Line(string text, string? css = null) => tip.Append(css == null ? "<br>" : $"<br><span class=\"{css}\">")
            .Append(WebUtility.HtmlEncode(text)).Append(css == null ? "" : "</span>");

        if (item.Quality > ItemQuality.None)
            tip.Append($"<br><span style=\"color:{color}\">{ItemLabels.Quality(item.Quality)}</span>");
        Line(item.Type ?? ItemLabels.Category(item.Category));
        if (ItemLabels.Profession(item.RequiredProfession) is { } prof)
            Line($"Sınıf: {prof}");
        if (item.RequiredWeaponSkill > 0)
            Line($"Silah Yeteneği: {item.RequiredWeaponSkill}");
        if (item.RequiredLevel > 0)
            Line($"Seviye: {item.RequiredLevel}");
        if (ItemLabels.Gender(item.RequiredGender) is { } gender)
            Line($"Cinsiyet: {gender}");
        if (item.RequiredStrength > 0)
            Line($"Kuvvet: {item.RequiredStrength}");
        if (item.RequiredAgility > 0)
            Line($"Çeviklik: {item.RequiredAgility}");
        if (item.RequiredVitality > 0)
            Line($"Direnç: {item.RequiredVitality}");
        if (item.RequiredSpirit > 0)
            Line($"Mana: {item.RequiredSpirit}");

        if (item.MinAttack > 0 || item.MaxAttack > 0)
            Line($"Saldırı: {item.MinAttack}-{item.MaxAttack}");
        if (item.Defense > 0)
            Line($"Savunma: +{item.Defense}");
        if (item.MagicAttack > 0)
            Line($"Büyü Sal: +{item.MagicAttack}");
        if (item.MagicDefense > 0)
            Line($"Büyü Sav: +%{item.MagicDefense}");
        if (item.Dexterity > 0)
            Line($"Çeviklik: +{item.Dexterity}");
        if (item.Dodge > 0)
            Line($"Sıyrılma: +{item.Dodge}");
        if (item.Life > 0)
            Line($"HP: +{item.Life}");
        if (item.Mana > 0)
            Line($"Büyü: +{item.Mana}");

        if (entry != null)
        {
            if (entry.Bless > 0)
                Line($"Kutsanmış: -{entry.Bless}%", "good");
            if (entry.Enchant > 0)
                Line($"Büyülü: HP +{entry.Enchant}", "good");
            if (ItemLabels.Socket(entry.Gem1) is { } g1)
                Line(g1, "gem");
            if (ItemLabels.Socket(entry.Gem2) is { } g2)
                Line(g2, "gem");
            if (ItemLabels.Durability(item, entry.Amount, entry.AmountLimit) is var (label, value))
                Line($"{label}: {value}");
            if (entry.StackAmount > 1)
                Line($"Adet: {entry.StackAmount}");
            if (entry.Locked)
                Line("Kilitli", "bad");
        }
        else
        {
            if (ItemLabels.Socket(item.Gem1) is { } gem1)
                Line(gem1, "gem");
            if (ItemLabels.Socket(item.Gem2) is { } gem2)
                Line(gem2, "gem");
            if (ItemLabels.Durability(item) is var (label, value))
                Line($"{label}: {value}");
            if (item.StackLimit > 1)
                Line($"Maks Yığın: {item.StackLimit}");
        }

        if (item.Price > 0)
            Line($"Fiyat: {item.Price.ToString("N0", Tr)}");
        if (item.EmoneyPrice > 0)
            Line($"FP: {item.EmoneyPrice.ToString("N0", Tr)}");
        if (!string.IsNullOrWhiteSpace(item.Description))
            tip.Append("<span class=\"tip-desc\">").Append(WebUtility.HtmlEncode(item.Description)).Append("</span>");
        if (entry != null)
            tip.Append($"<span class=\"tip-id\">#{entry.ItemId} · tür {typeId}</span>");

        string icon = string.IsNullOrEmpty(item.Icon) ? "/assets/icons/items/default.png" : "/assets/" + item.Icon;
        string count = entry?.StackAmount > 1 ? $"<span class=\"count\">{entry.StackAmount}</span>" : "";
        string light = Light(typeId) is { } l ? $"<span class=\"light {l}\"></span>" : "";
        output.Content.SetHtmlContent(
            $"<img src=\"{WebUtility.HtmlEncode(icon)}\" alt=\"\">{light}{count}<span class=\"tip\">{tip}</span>");
    }

    // The light the client's item grid draws over a slot (Conquer.exe 0x6bea15): by the type's
    // last digit below 1000000 outside the gems' 700000-800000, none for 200xxx and the
    // 350xxx-380xxx accessories; yellow for dragon balls and meteors (1088000-1088002) and
    // 1100003, 1100006, 1100009. Gems' own lights (a table by type) aren't drawn.
    public static string? Light(uint type)
    {
        if (type is >= 1088000 and <= 1088002 or 1100003 or 1100006 or 1100009)
            return "yellow";
        if (type >= 1000000 || type is >= 700000 and <= 800000 || type / 1000 % 1000 is 200 or 350 or 360 or 370 or 380)
            return null;
        return (type % 10) switch
        {
            9 => "fire",
            8 => "red",
            7 => "blue",
            6 => "royal-blue",
            _ => null,
        };
    }
}
