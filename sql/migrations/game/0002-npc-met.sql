-- The characters (data/characters.json) a player has spoken to, for their first-meeting lines
CREATE TABLE `npc_met` (
  `CharacterID` INTEGER NOT NULL,
  `NpcID` INTEGER NOT NULL,
  PRIMARY KEY (`CharacterID`, `NpcID`)
);
