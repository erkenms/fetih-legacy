namespace Fetih.Web.TagHelpers;

using Microsoft.AspNetCore.Razor.TagHelpers;

// <big-button kind="gold" href="/indir">Oyunu İndir</big-button>:
// the big glossy link, gold for download, red for sign-up, discord for Discord.
public class BigButtonTagHelper : TagHelper
{
    public string Kind { get; set; } = "red";

    public string Href { get; set; } = "#";

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = "a";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "big " + this.Kind);
        output.Attributes.SetAttribute("href", this.Href);
        output.PreContent.SetHtmlContent("<b>");
        output.Content.SetHtmlContent(await output.GetChildContentAsync());
        output.PostContent.SetHtmlContent("</b>");
    }
}
