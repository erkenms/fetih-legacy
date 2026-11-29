namespace Fetih.Shared.Models.Admin;

public class AdminArgs { public uint ActorAccountID { get; set; } }
public class CharacterArgs : AdminArgs { public uint CharacterID { get; set; } }
public class KickArgs : CharacterArgs { public string Reason { get; set; } }
public enum BroadcastChannel { Center, System, TopLeft }
public class BroadcastArgs : AdminArgs { public string Text { get; set; } public BroadcastChannel Channel { get; set; } }
