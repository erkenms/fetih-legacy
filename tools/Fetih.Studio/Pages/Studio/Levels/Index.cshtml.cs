namespace Fetih.Web.Pages.Studio.Levels;

using System.Globalization;
using Fetih.Game.Magic;
using Fetih.Game.States;
using Fetih.Web.Auth;
using Microsoft.AspNetCore.Mvc.RazorPages;

// The level, proficiency and study point curves, for reference: they're formulas in code
[Requires(Permission.Studio)]
public class IndexModel(ClientFiles client) : PageModel
{
    public List<LevelExp> Levels { get; } = ExperienceTable.Curve().ToList();
    public List<(ushort Level, uint Experience)> Proficiency { get; } = ProficiencyTable.Curve().ToList();
    public List<SubClassDefinition> SubClasses { get; private set; } = [];

    public void OnGet()
    {
        if (Directory.Exists(client.ClientDir))
            this.SubClasses = SubClassTable.Load(client.ClientDir).All.OrderBy(d => d.Id).ToList();
    }

    // Polyline points for values in a 120 x 30 box
    public static string Points(IReadOnlyList<double> values) =>
        string.Join(' ', values.Select((v, i) => string.Create(CultureInfo.InvariantCulture,
            $"{i * 120.0 / Math.Max(1, values.Count - 1):0.#},{29 - v * 28 / values.Max():0.#}")));
}
