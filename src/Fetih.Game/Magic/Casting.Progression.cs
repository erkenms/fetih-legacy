namespace Fetih.Game.Magic;

using Fetih.Game.Combat;
using Fetih.Game.Pk;
using static Fetih.Game.Packets.MsgUserAttrib;

public static partial class Casting
{
    // Experience from damage or healing, toward the spell's next level once the character
    // is high enough. A spell a rebirth put back to 0 goes up a level with any experience
    // from half its old level until it's back at it.
    public static async Task GainExperienceAsync(Client client, MagicType spell, uint amount)
    {
        if (amount == 0 || spell.NeedExperience == 0 || client.Character.Level < spell.NeedLevel ||
            !client.Skills.TryGetSpell(spell.Type, out var learned) || learned.Level != spell.Level)
            return;
        ulong experience = (ulong)learned.Experience + amount;
        ushort level = learned.Level;
        if (LevelsUp(learned, experience, spell.NeedExperience) &&
            Kernel.Magics.TryGet(spell.Type, (ushort)(level + 1), out _))
        {
            experience = experience >= spell.NeedExperience ? experience - spell.NeedExperience : 0;
            level++;
        }
        await SetAsync(client, spell.Type,
            learned with { Level = level, Experience = (uint)Math.Min(experience, uint.MaxValue) },
            learned.Level, "experience");
    }

    public static bool LevelsUp(SkillLevel learned, ulong experience, uint needExperience) =>
        experience >= needExperience ||
        learned.Level < learned.OldLevel && learned.Level >= learned.OldLevel / 2;

    public static async Task SetAsync(Client client, ushort magicType, SkillLevel spell, ushort fromLevel, string reason)
    {
        client.Skills.SetSpell(magicType, spell);
        await client.SendAsync(new MsgMagicInfo(magicType, spell.Level, spell.Experience));
        if (spell.Level != fromLevel)
            LogEvents.For(typeof(Casting), LogEvents.MagicLevel).Information(
                "{Name} magic {MagicType} went from level {FromLevel} to {Level} ({Reason})",
                client.Character.Name, magicType, fromLevel, spell.Level, reason);
    }

    public static async Task<bool> LearnAsync(Client client, ushort magicType, ushort level, string reason, uint experience = 0)
    {
        if (client.Character == null || !Kernel.Magics.TryGet(magicType, level, out var spell))
            return false;
        client.Skills.SetSpell(magicType, new SkillLevel(level, experience));
        await client.SendAsync(new MsgMagicInfo(magicType, level, experience));
        LogEvents.For(typeof(Casting), LogEvents.MagicLearned).Information(
            "{Name} learned {MagicName} {MagicType} at level {Level} ({Reason})",
            client.Character.Name, spell.Name, magicType, level, reason);
        return true;
    }

    // The client takes the spell off its skill window on MsgAction 109 with the type in Command
    public static async Task<bool> ForgetAsync(Client client, ushort magicType, string reason)
    {
        if (!client.Skills.ForgetSpell(magicType))
            return false;
        await client.SendAsync(MsgAction.RemoveSpell(client.ID, magicType));
        LogEvents.For(typeof(Casting), LogEvents.MagicForgotten).Information(
            "{Name} forgot magic {MagicType} ({Reason})", client.Character.Name, magicType, reason);
        return true;
    }

    public static async Task SendAllAsync(Client client)
    {
        foreach (var (type, spell) in client.Skills.AllSpells())
            await client.SendAsync(new MsgMagicInfo(type, spell.Level, spell.Experience));
    }

}
