-- Quest state per character. No row is "not accepted" (status 2).
CREATE TABLE `task` (
  `CharacterID` INTEGER NOT NULL,
  `TaskID` INTEGER NOT NULL,
  `Status` INTEGER NOT NULL,
  `Counter1` INTEGER NOT NULL DEFAULT 0,
  `Counter2` INTEGER NOT NULL DEFAULT 0,
  `Counter3` INTEGER NOT NULL DEFAULT 0,
  `Counter4` INTEGER NOT NULL DEFAULT 0,
  `Counter5` INTEGER NOT NULL DEFAULT 0,
  `Counter6` INTEGER NOT NULL DEFAULT 0,
  `Counter7` INTEGER NOT NULL DEFAULT 0,
  `AcceptedAt` TEXT NOT NULL,
  `EndsAt` TEXT DEFAULT NULL,
  PRIMARY KEY (`CharacterID`, `TaskID`)
);
