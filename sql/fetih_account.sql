CREATE TABLE `account_authority` (
  `AuthorityID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `AuthorityName` TEXT NOT NULL UNIQUE
);

INSERT INTO `account_authority` VALUES (1,'Player'),(2,'Moderator'),(3,'Game Manager'),(4,'Project Manager'),(5,'Administrator');

CREATE TABLE `account_status` (
  `StatusID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `StatusName` TEXT NOT NULL UNIQUE
);

INSERT INTO `account_status` VALUES (1,'Registered'),(2,'Activated'),(3,'Limited'),(4,'Locked'),(5,'Banned');

CREATE TABLE `account` (
  `AccountID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Email` TEXT NOT NULL COLLATE NOCASE UNIQUE,
  `SrpSalt` TEXT DEFAULT NULL,
  `SrpVerifier` TEXT DEFAULT NULL,
  `AuthorityID` INTEGER NOT NULL DEFAULT 1 REFERENCES `account_authority`(`AuthorityID`),
  `StatusID` INTEGER NOT NULL DEFAULT 1 REFERENCES `account_status`(`StatusID`),
  `IPAddress` TEXT DEFAULT NULL,
  `Registered` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE `logins` (
  `Timestamp` TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `AccountID` INTEGER NOT NULL REFERENCES `account`(`AccountID`),
  `IPAddress` TEXT NOT NULL,
  PRIMARY KEY (`AccountID`, `Timestamp`)
);

CREATE TABLE `realm` (
  `RealmID` INTEGER PRIMARY KEY AUTOINCREMENT,
  `Name` TEXT NOT NULL UNIQUE,
  `AuthorityID` INTEGER NOT NULL DEFAULT 1 REFERENCES `account_authority`(`AuthorityID`),
  `GameIPAddress` TEXT NOT NULL DEFAULT '127.0.0.1',
  `RpcIPAddress` TEXT NOT NULL DEFAULT '127.0.0.1',
  `GamePort` INTEGER NOT NULL DEFAULT 5816,
  `RpcPort` INTEGER NOT NULL DEFAULT 5817
);

INSERT INTO `realm` VALUES (1,'Altay',1,'172.16.60.1','127.0.0.1',5816,5817);
