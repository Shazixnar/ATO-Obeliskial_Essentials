# 2.0.6 - 2026-12-25

- 修复联机选人黑屏。恢复游戏 1.8 原生的就绪确认、DLC 列表同步、读档和房间设置传输。选人列表按职业扩容并为模组英雄分配独立位置。
- Restored the game's 1.8 hero selection flow for co-op readiness, DLC lists, save loading and sandbox sync. Hero rows expand to fit modded heroes and clones.
- 联机诊断会在日志中标出选人阶段、已加载的插件版本与构建标识、同步等待和战斗异常。分配角色槽位时使用内部名称。
- Added co-op logs for loaded plugin builds, hero selection, synchronization waits and battle errors. Slot allocation uses language-independent names.

# 2.0.5 - 2026-11-28

Unofficial continuation of the version line started by @Binbin. Published without confirmation because the original author could not be reached.

Re-release of 2.0.4 under a new version number, because 2.0.4 had already been published and could not be overwritten on Thunderstore.

No functional changes. Plugin GUID is unchanged (`com.stiffmeds.obeliskialessentials`), so existing dependants still resolve it.

# 2.0.4 - 2026-11-28

Unofficial continuation of the version line started by @Binbin. Published without confirmation because the original author could not be reached.

README now states the maintainer status explicitly; plugin metadata and build version are aligned to 2.0.4.

# 2.0.3

Update for the current game version (2026.11.26).

Harmony patches are now applied class by class, so one obsolete patch target can no longer disable every patch that follows it.

Removed the obsolete `Globals.GetResourceEffect` patch (the method no longer exists in the game).

Map export no longer uses the removed `MapManager.mapList`; it walks `worldTransform` instead.

Score and leaderboard submission to Steam is no longer blocked.

# 2.0.2

Rebuilt from the upstream source for the current game version.

# 2.0.1

Shifted Traits and associated functions to Obeliskial Content

# 2.0.0

Update for AtO v1.7.6.3

Reworked export to automatically update

Added all aura/curse updates from hero, perk, and card mods to here to reduce lag

# 1.6.4

Update for AtO v1.7.5

# 1.6.3

Update for AtO v1.7.3.2

Hopefully fixed PC based export of sprites on current patch

Updated to allow DuplicateHeroes to work

# 1.6.2

Fixed node export to include position data

Added debug logging config option

Update for AtO v1.7.3.1

# 1.6.1

Update for AtO v1.7.2

Updated to allow up to 64 heroes.

Hopefully fixed PC based export of sprites

Added button to refresh content (only adds content, does not delete currently added content)

# 1.6.0

Initial Update for AtO v1.7.0

Known Issue: Possible issue when using a large number of hero mods. Will be rectified soon.

# 1.5.8

Fixed issue with SpecialValue export

Allowed perk level to be directly changed

<!-- Update for AtO v1.7.0 -->

# 1.5.7

Windows compatibility

# 1.5.6

Updated to allow for more modded heroes to be added.

# 1.5.5

Fixed issue with display of certain damage types for new cards.

Partial update to Text Display system

# 1.5.4

Secondary update for AtO v1.6.20.

Added proper imports/exports of new features

<!-- Updated text adding system -->

# 1.5.3

Temporary update for AtO v1.6.20, not all features are working.

# 1.5.2

Fixed card descriptions when multiple % based damage increases on an item.

Added "Heal Attacker" for Item.HealPercent and Item.HealQuantity.

Added description for Item.Energy when granting energy to someone other than self.

Fixed sprite export for Mac.

# 1.5.1

Prevented a bunch of things from being improperly turned into English when using non-English languages.

Fixed GetRandomCardIdByTypeAndRandomRarity

Added additional functions to the HeroFunctions

# 1.5.0

Updated for AtO version 1.6

# 1.4.9

Updated to allow proper NPC loading/upgrading in combats

Cards now properly display the Stealth Icon and should properly display all X values.

Added useful Custom Functions for Hero creation and more

AddTextToCardDescription now refreshes description when added - allows it to be used more widely

# 1.4.8

Fixed export issue of with IncreasedDirectDamageReceived

Fixed LootMisc

# 1.4.7

Temporary fix for not being able to load into Multiplayer games with "offscreen" heroes.

# 1.4.6

Fixed a text issue with "Dispel all" in the case where a card also has certain types of Special Values.

Fixed a text issue with transforming more than one aura/curses

Updated the adding text system

Custom text should appear properly in combat (assuming the text system is used). This is still not updated to use precalculated values.

# 1.4.5

Updated the Text system.

# 1.4.4

Alphabetized hero selection and added scroll. All modded heroes will now be present regardless of their original OrderInList property.

Multiple dispels are now displayed when special values are used.

Text is now properly combined for dual damage cards when damage is transformed

Card Descriptions can now handle "When you apply X Aura/Curse Apply Y Aura/Curse to All Heroes/Enemies"

Data export should now properly include descriptionIds.

Data export/import now includes Singularity cards

Profile Editor now can edit madness levels

# 1.4.3

Fixed a bug where the game would crash when completing a run.

# 1.4.2

Updated text on "Reduce cost by -1" to be "Increase Cost by 1"

# 1.4.1

Hopefully fixed the bug where the game would crash on Windows after completing a run.

If it does not work on Mac, roll back to v1.4.0

# 1.4.0

Initial update for AtO v1.5.0

This is an Initial update, so chances of bugs are relatively high.

# 1.3.0

Initial update for AtO v1.4.

# 1.2.6

New checksum method and Falo Rowi-specific checksums.

# 1.2.5

Card description fix for Tabula Rasa.

# 1.2.4

Fixed the same issue as 1.2.3, but for gold/experience!

# 1.2.3

Fixed a vanilla (!) issue where no hellmodemob could bug card rewards.

# 1.2.2

Fixed references to Mac rather than Windows!

# 1.2.1

Developer Tools (F2): Calculate Checksums.

# 1.2.0

Developer Tools (F2): change starting node, card image export, Tome of Knowledge Discord bot data export, activate event, activate combat and write Caravan shop to log.
Profile Editor (F2): change supplies, lock/unlock heroes, change hero XP/rank progression and lock/unlock cards.
Updated Consistency option to work for AtO v1.3.02.
New option to skip logos on startup (enabled by default).

# 1.1.0

Developer Tools (F2): +150 party XP; set enemy HP to 1; disable AtO buttons.
AddModVersionText has been deprecated and replaced with RegisterMod.
New properties from Queen DLC.
New option to remove Paradox integration and telemetry (enabled by default).

# 1.0.3

Change Hero Selection Manager spacing.

# 1.0.2

Updated BepInEx dependency zzzzz.

# 1.0.1

Added dependency to original BepInEx pack (now that it's updated - woo!).
Removed BepInEx pack from this mod.

# 1.0.0

Initial release.
