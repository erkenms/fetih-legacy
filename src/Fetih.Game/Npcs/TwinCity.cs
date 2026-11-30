namespace Fetih.Game.Npcs;

public static class TwinCity
{
    public const uint GuardID = 30104;

    public static Task GuardAsync(NpcTalk talk) => talk
        .Text("Şehrin güvenliğinden ben sorumluyum. Hiçbir kötü adam buradan kaçamaz.")
        .Choice("Vay, harika.", MsgTaskDialog.NoOption)
        .Face(30)
        .ShowAsync();
}
