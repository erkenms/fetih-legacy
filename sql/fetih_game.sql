CREATE TABLE `character` (
  `CharacterID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `AccountID` INTEGER NOT NULL UNIQUE,
  `Name` TEXT NOT NULL COLLATE NOCASE UNIQUE,
  `Spouse` TEXT NOT NULL COLLATE NOCASE DEFAULT 'None',
  `Mesh` INTEGER NOT NULL DEFAULT 1003,
  `Avatar` INTEGER NOT NULL DEFAULT 1,
  `Hairstyle` INTEGER NOT NULL DEFAULT 535,
  `Silver` INTEGER NOT NULL DEFAULT 1000,
  `Jewels` INTEGER NOT NULL DEFAULT 0,
  `StoredSilver` INTEGER NOT NULL DEFAULT 0,
  `CurrentClass` INTEGER NOT NULL DEFAULT 10,
  `PreviousClass` INTEGER NOT NULL DEFAULT 0,
  `AncestorClass` INTEGER NOT NULL DEFAULT 0,
  `Rebirths` INTEGER NOT NULL DEFAULT 0,
  `FirstLifeLevel` INTEGER NOT NULL DEFAULT 0,
  `SecondLifeLevel` INTEGER NOT NULL DEFAULT 0,
  `Level` INTEGER NOT NULL DEFAULT 1,
  `Experience` INTEGER NOT NULL DEFAULT 0,
  `MapID` INTEGER NOT NULL DEFAULT 1002,
  `X` INTEGER NOT NULL DEFAULT 430,
  `Y` INTEGER NOT NULL DEFAULT 380,
  `Virtue` INTEGER NOT NULL DEFAULT 0,
  `Strength` INTEGER NOT NULL DEFAULT 4,
  `Agility` INTEGER NOT NULL DEFAULT 6,
  `Vitality` INTEGER NOT NULL DEFAULT 12,
  `Spirit` INTEGER NOT NULL DEFAULT 0,
  `AttributePoints` INTEGER NOT NULL DEFAULT 0,
  `HealthPoints` INTEGER NOT NULL DEFAULT 12,
  `ManaPoints` INTEGER NOT NULL DEFAULT 0,
  `KillPoints` INTEGER NOT NULL DEFAULT 0,
  `EnlightenPoints` INTEGER NOT NULL DEFAULT 0,
  `QuizPoints` INTEGER NOT NULL DEFAULT 0,
  `VIPLevel` INTEGER NOT NULL DEFAULT 0,
  `HeavenBlessing` TEXT DEFAULT NULL,
  `OnlineTrainingExp` INTEGER NOT NULL DEFAULT 0,
  `BlessedHuntingExp` INTEGER NOT NULL DEFAULT 0,
  `OfflineTrainingSince` TEXT DEFAULT NULL,
  `OfflineReturnMapID` INTEGER NOT NULL DEFAULT 0,
  `OfflineReturnX` INTEGER NOT NULL DEFAULT 0,
  `OfflineReturnY` INTEGER NOT NULL DEFAULT 0,
  `ExpBallDay` TEXT DEFAULT NULL,
  `ExpBallsUsed` INTEGER NOT NULL DEFAULT 0,
  `FlowerSentDay` TEXT DEFAULT NULL,
  `SecondPassword` INTEGER NOT NULL DEFAULT 0,
  `MutedUntil` TEXT DEFAULT NULL,
  `NameChanged` INTEGER NOT NULL DEFAULT 0,
  `ActiveSubClass` INTEGER NOT NULL DEFAULT 0,
  `StudyPoints` INTEGER NOT NULL DEFAULT 0,
  `LuckyTime` INTEGER NOT NULL DEFAULT 0,
  `Registered` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);
-- 5619 client requires player CharacterIDs >= 1,000,000 (below that are NPCs/monsters)
INSERT INTO `sqlite_sequence` (`name`, `seq`) VALUES ('character', 999999);

CREATE TABLE `item` (
  `ItemID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `CharacterID` INTEGER NOT NULL,
  `TypeID` INTEGER NOT NULL,
  `Position` INTEGER NOT NULL DEFAULT 0,
  `Amount` INTEGER NOT NULL DEFAULT 0,
  `AmountLimit` INTEGER NOT NULL DEFAULT 0,
  `StackAmount` INTEGER NOT NULL DEFAULT 1,
  `Gem1` INTEGER NOT NULL DEFAULT 0,
  `Gem2` INTEGER NOT NULL DEFAULT 0,
  `Plus` INTEGER NOT NULL DEFAULT 0,
  `Bless` INTEGER NOT NULL DEFAULT 0,
  `Enchant` INTEGER NOT NULL DEFAULT 0,
  `PlusProgress` INTEGER NOT NULL DEFAULT 0,
  `Color` INTEGER NOT NULL DEFAULT 3,
  `Package` INTEGER NOT NULL DEFAULT 0,
  `Locked` INTEGER NOT NULL DEFAULT 0,
  `UnlocksAt` TEXT DEFAULT NULL,
  `RefineryKind` INTEGER NOT NULL DEFAULT 0,
  `RefineryLevel` INTEGER NOT NULL DEFAULT 0,
  `RefineryPower` INTEGER NOT NULL DEFAULT 0,
  `RefineryExpiresAt` TEXT DEFAULT NULL,
  `StableKind` INTEGER NOT NULL DEFAULT 0,
  `StableLevel` INTEGER NOT NULL DEFAULT 0,
  `StablePower` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_item_character` ON `item`(`CharacterID`);

CREATE TABLE `friend` (
  `CharacterID` INTEGER NOT NULL,
  `FriendID` INTEGER NOT NULL,
  PRIMARY KEY (`CharacterID`, `FriendID`)
);

CREATE TABLE `enemy` (
  `CharacterID` INTEGER NOT NULL,
  `EnemyID` INTEGER NOT NULL,
  `AddedAt` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`CharacterID`, `EnemyID`)
);
CREATE INDEX `idx_enemy_enemy` ON `enemy`(`EnemyID`);

CREATE TABLE `trade_partner` (
  `CharacterID` INTEGER NOT NULL,
  `PartnerID` INTEGER NOT NULL,
  `Since` TEXT NOT NULL,
  PRIMARY KEY (`CharacterID`, `PartnerID`)
);

CREATE TABLE `magic` (
  `CharacterID` INTEGER NOT NULL,
  `Type` INTEGER NOT NULL,
  `Level` INTEGER NOT NULL DEFAULT 0,
  `Experience` INTEGER NOT NULL DEFAULT 0,
  `OldLevel` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`CharacterID`, `Type`)
);

CREATE TABLE `proficiency` (
  `CharacterID` INTEGER NOT NULL,
  `Type` INTEGER NOT NULL,
  `Level` INTEGER NOT NULL DEFAULT 0,
  `Experience` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`CharacterID`, `Type`)
);

CREATE TABLE `syndicate` (
  `SyndicateID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Name` TEXT NOT NULL COLLATE NOCASE UNIQUE,
  `LeaderID` INTEGER NOT NULL,
  `Fund` INTEGER NOT NULL DEFAULT 0,
  `ConquerPointsFund` INTEGER NOT NULL DEFAULT 0,
  `Announcement` TEXT NOT NULL DEFAULT '',
  `AnnouncementDate` INTEGER NOT NULL DEFAULT 0,
  `Level` INTEGER NOT NULL DEFAULT 1,
  `RequiredLevel` INTEGER NOT NULL DEFAULT 1,
  `RequiredRebirths` INTEGER NOT NULL DEFAULT 0,
  `RequiredProfessions` INTEGER NOT NULL DEFAULT 0,
  `Created` INTEGER NOT NULL DEFAULT 0,
  `LastOpenTotem` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `syndicate_member` (
  `CharacterID` INTEGER PRIMARY KEY,
  `SyndicateID` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL DEFAULT 200,
  `SilverDonation` INTEGER NOT NULL DEFAULT 0,
  `ConquerPointsDonation` INTEGER NOT NULL DEFAULT 0,
  `Joined` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_syndicate_member_syn` ON `syndicate_member`(`SyndicateID`);

CREATE TABLE `syndicate_relation` (
  `SyndicateID` INTEGER NOT NULL,
  `TargetID` INTEGER NOT NULL,
  `Kind` INTEGER NOT NULL,
  PRIMARY KEY (`SyndicateID`, `TargetID`)
);

CREATE TABLE `syndicate_totem_pole` (
  `SyndicateID` INTEGER NOT NULL,
  `Type` INTEGER NOT NULL,
  `Enhancement` INTEGER NOT NULL DEFAULT 0,
  `EnhancementExpiration` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`SyndicateID`, `Type`)
);

CREATE TABLE `syndicate_totem` (
  `ItemID` INTEGER PRIMARY KEY,
  `SyndicateID` INTEGER NOT NULL,
  `CharacterID` INTEGER NOT NULL,
  `Type` INTEGER NOT NULL
);
CREATE INDEX `idx_syndicate_totem_syn` ON `syndicate_totem`(`SyndicateID`);
CREATE INDEX `idx_syndicate_totem_char` ON `syndicate_totem`(`CharacterID`);

CREATE TABLE `family` (
  `FamilyID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Name` TEXT NOT NULL COLLATE NOCASE UNIQUE,
  `LeaderID` INTEGER NOT NULL,
  `Fund` INTEGER NOT NULL DEFAULT 0,
  `Level` INTEGER NOT NULL DEFAULT 1,
  `Announcement` TEXT NOT NULL DEFAULT '',
  `Created` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `family_member` (
  `CharacterID` INTEGER PRIMARY KEY,
  `FamilyID` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL DEFAULT 10,
  `Donation` INTEGER NOT NULL DEFAULT 0,
  `Joined` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_family_member_fam` ON `family_member`(`FamilyID`);

CREATE TABLE `family_relation` (
  `FamilyID` INTEGER NOT NULL,
  `TargetID` INTEGER NOT NULL,
  `Kind` INTEGER NOT NULL,
  PRIMARY KEY (`FamilyID`, `TargetID`)
);

CREATE TABLE `family_occupy` (
  `NpcID` INTEGER PRIMARY KEY,
  `FamilyID` INTEGER NOT NULL,
  `Days` INTEGER NOT NULL DEFAULT 0,
  `RevenueClaimed` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `family_war_signup` (
  `FamilyID` INTEGER PRIMARY KEY,
  `NpcID` INTEGER NOT NULL
);

CREATE TABLE `elite_pk_reward` (
  `CharacterID` INTEGER PRIMARY KEY,
  `Group` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL,
  `Name` TEXT NOT NULL DEFAULT '',
  `Claimed` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `team_pk_reward` (
  `Event` INTEGER NOT NULL,
  `LeaderID` INTEGER NOT NULL,
  `Group` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL,
  `Name` TEXT NOT NULL DEFAULT '',
  `Claimed` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`Event`, `LeaderID`)
);

CREATE TABLE `guild_pk_entry` (
  `SyndicateID` INTEGER PRIMARY KEY,
  `Name` TEXT NOT NULL DEFAULT '',
  `Seed` INTEGER NOT NULL,
  `ContestPoints` INTEGER NOT NULL DEFAULT 0,
  `Played` INTEGER NOT NULL DEFAULT 0,
  `Points` INTEGER NOT NULL DEFAULT 0,
  `Score` INTEGER NOT NULL DEFAULT 0,
  `FinalRank` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `guild_pk_prize` (
  `SyndicateID` INTEGER NOT NULL,
  `Kind` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL,
  `Expires` TEXT NOT NULL,
  `Claimed` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`SyndicateID`, `Kind`)
);

CREATE TABLE `guild_pk_exploit` (
  `CharacterID` INTEGER PRIMARY KEY,
  `Exploits` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `guild_reward_pool` (
  `SyndicateID` INTEGER NOT NULL,
  `Event` INTEGER NOT NULL,
  `ConquerPoints` INTEGER NOT NULL DEFAULT 0,
  `Silver` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`SyndicateID`, `Event`)
);

CREATE TABLE `guild_reward_share` (
  `SyndicateID` INTEGER NOT NULL,
  `Event` INTEGER NOT NULL,
  `CharacterID` INTEGER NOT NULL,
  `Name` TEXT NOT NULL DEFAULT '',
  `Exploits` INTEGER NOT NULL DEFAULT 0,
  `ConquerPoints` INTEGER NOT NULL DEFAULT 0,
  `Silver` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`SyndicateID`, `Event`, `CharacterID`)
);

CREATE TABLE `arena` (
  `CharacterID` INTEGER PRIMARY KEY,
  `Points` INTEGER NOT NULL DEFAULT 0,
  `Day` INTEGER NOT NULL DEFAULT 0,
  `WinsToday` INTEGER NOT NULL DEFAULT 0,
  `LossesToday` INTEGER NOT NULL DEFAULT 0,
  `WinsTotal` INTEGER NOT NULL DEFAULT 0,
  `LossesTotal` INTEGER NOT NULL DEFAULT 0,
  `HonorPoints` INTEGER NOT NULL DEFAULT 0,
  `HonorTotal` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `arena_season` (
  `Season` INTEGER NOT NULL,
  `Rank` INTEGER NOT NULL,
  `CharacterID` INTEGER NOT NULL,
  `Name` TEXT NOT NULL DEFAULT '',
  `Mesh` INTEGER NOT NULL DEFAULT 0,
  `Level` INTEGER NOT NULL DEFAULT 0,
  `Class` INTEGER NOT NULL DEFAULT 0,
  `Points` INTEGER NOT NULL DEFAULT 0,
  `Wins` INTEGER NOT NULL DEFAULT 0,
  `Losses` INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (`Season`, `Rank`)
);

CREATE TABLE `nobility` (
  `CharacterID` INTEGER PRIMARY KEY,
  `Donation` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `flower` (
  `CharacterID` INTEGER PRIMARY KEY,
  `RedRoses` INTEGER NOT NULL DEFAULT 0,
  `RedRosesToday` INTEGER NOT NULL DEFAULT 0,
  `Lilies` INTEGER NOT NULL DEFAULT 0,
  `LiliesToday` INTEGER NOT NULL DEFAULT 0,
  `Orchids` INTEGER NOT NULL DEFAULT 0,
  `OrchidsToday` INTEGER NOT NULL DEFAULT 0,
  `Tulips` INTEGER NOT NULL DEFAULT 0,
  `TulipsToday` INTEGER NOT NULL DEFAULT 0,
  `TodayDate` TEXT DEFAULT NULL
);

CREATE TABLE `guild_war` (
  `ID` INTEGER PRIMARY KEY,
  `WinnerGuildID` INTEGER NOT NULL DEFAULT 0,
  `HolderGuildID` INTEGER NOT NULL DEFAULT 0,
  `RewardClaimed` INTEGER NOT NULL DEFAULT 0,
  `WonAt` TEXT DEFAULT NULL
);

CREATE TABLE `message_board` (
  `Channel` INTEGER NOT NULL,
  `CharacterID` INTEGER NOT NULL,
  `SyndicateID` INTEGER NOT NULL DEFAULT 0,
  `AuthorName` TEXT NOT NULL COLLATE NOCASE,
  `Message` TEXT NOT NULL,
  `PostedAt` TEXT NOT NULL,
  PRIMARY KEY (`Channel`, `CharacterID`)
);
CREATE INDEX `idx_board_channel_syn` ON `message_board`(`Channel`, `SyndicateID`, `PostedAt`);

CREATE TABLE `detained_item` (
  `DetainID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `ItemID` INTEGER NOT NULL DEFAULT 0,
  `TargetID` INTEGER NOT NULL,
  `TargetName` TEXT NOT NULL COLLATE NOCASE,
  `HunterID` INTEGER NOT NULL,
  `HunterName` TEXT NOT NULL COLLATE NOCASE,
  `Cost` INTEGER NOT NULL DEFAULT 0,
  `DetainedAt` TEXT NOT NULL,
  `Redeemed` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_detained_target` ON `detained_item`(`TargetID`);
CREATE INDEX `idx_detained_hunter` ON `detained_item`(`HunterID`);

CREATE TABLE `mentor` (
  `ApprenticeID` INTEGER PRIMARY KEY,
  `MentorID` INTEGER NOT NULL,
  `Enrolled` INTEGER NOT NULL DEFAULT 0,
  `Experience` INTEGER NOT NULL DEFAULT 0,
  `Blessing` INTEGER NOT NULL DEFAULT 0,
  `Composition` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_mentor_mentor` ON `mentor`(`MentorID`);

CREATE TABLE `mentor_reward` (
  `CharacterID` INTEGER PRIMARY KEY,
  `Experience` INTEGER NOT NULL DEFAULT 0,
  `Blessing` INTEGER NOT NULL DEFAULT 0,
  `Composition` INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE `subclass` (
  `CharacterID` INTEGER NOT NULL,
  `SubClassID` INTEGER NOT NULL,
  `Level` INTEGER NOT NULL DEFAULT 1,
  `Phase` INTEGER NOT NULL DEFAULT 1,
  PRIMARY KEY (`CharacterID`, `SubClassID`)
);

CREATE TABLE `broadcast` (
  `ID` INTEGER PRIMARY KEY,
  `Position` INTEGER NOT NULL,
  `CharacterID` INTEGER NOT NULL,
  `SenderName` TEXT NOT NULL COLLATE NOCASE,
  `Message` TEXT NOT NULL,
  `Addition` INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX `idx_broadcast_pos` ON `broadcast`(`Position`);

CREATE TABLE `web_audit` (
  `ID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Timestamp` TEXT NOT NULL,
  `AccountID` INTEGER NOT NULL,
  `Username` TEXT NOT NULL COLLATE NOCASE,
  `IPAddress` TEXT DEFAULT NULL,
  `Action` TEXT NOT NULL,
  `TargetType` TEXT DEFAULT NULL,
  `TargetID` TEXT DEFAULT NULL,
  `Summary` TEXT DEFAULT NULL,
  `Before` TEXT DEFAULT NULL,
  `After` TEXT DEFAULT NULL
);
CREATE INDEX `idx_web_audit_ts` ON `web_audit`(`Timestamp`);
CREATE INDEX `idx_web_audit_acc` ON `web_audit`(`AccountID`);
CREATE INDEX `idx_web_audit_target` ON `web_audit`(`TargetType`, `TargetID`);

CREATE TABLE `web_announcement` (
  `ID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Title` TEXT NOT NULL,
  `Channel` TEXT NOT NULL,
  `Message` TEXT NOT NULL,
  `IntervalMinutes` INTEGER NOT NULL,
  `Enabled` INTEGER NOT NULL DEFAULT 1,
  `StartAt` TEXT DEFAULT NULL,
  `EndAt` TEXT DEFAULT NULL,
  `LastSentAt` TEXT DEFAULT NULL,
  `CreatedBy` INTEGER NOT NULL DEFAULT 0,
  `CreatedAt` TEXT NOT NULL,
  `UpdatedAt` TEXT NOT NULL
);
CREATE INDEX `idx_web_ann_enabled` ON `web_announcement`(`Enabled`);

CREATE TABLE `web_server_settings` (
  `ID` INTEGER PRIMARY KEY,
  `MaintenanceEnabled` INTEGER NOT NULL DEFAULT 0,
  `MaintenanceMessage` TEXT NOT NULL DEFAULT '',
  `Motd` TEXT NOT NULL DEFAULT '',
  `UpdatedBy` INTEGER NOT NULL DEFAULT 0,
  `UpdatedAt` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);
