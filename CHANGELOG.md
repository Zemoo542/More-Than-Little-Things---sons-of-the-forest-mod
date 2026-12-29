# Changelog

## 1.0.5

- Fixed a bug that could prevent you from opening the inventory, switching weapons or picking up items while holding the Brute Club, Tennis Racket or Climbing Axe.
- Fixed the Climbing Axe sometimes leaving the rolled-up inventory mat in your hand. The axe is now put away before the inventory opens.

## 1.0.4

- Enlarged the Upgraded Rock, Katana, several axes and other inventory items. Adjusted spacing to reduce overlap.
- Rabbit Fur Boots now stand upright side by side. The Climbing Axe and Tennis Racket lie flat on the mat, clear of the sticks.
- Added hover descriptions for LOD, Global Illumination and Night Sky. Their arrows now match the game's disabled arrows at the first and last options.
- Golf carts now retry spawning tennis rackets if the item data isn't ready yet.
- Reduced repeated checks for wildlife and nearby dropped meat and fish.

## 1.0.3

- Fixed a failed tennis racket spawn stopping other The Forest item features for the rest of the session.
- Fixed low melee and thrown damage on upgraded and incendiary spears. They now deal 1.5Ã— the damage of a crafted spear.
- Fixed incendiary spear ignition and fire on impact. The Incendiary Spear and Upgraded Rock now use the game's standard lighting prompt.
- Reorganized the inventory to reduce overlap. Spears are grouped together, the Brute Club sits beside the Crafted Club, and bags are grouped with their contents.
- Rabbit Fur Boots can now be worn or removed with left-click. Their bonuses apply only while worn. Other players can see the boots in co-op, and wearing them leaves Tactical Soldier clothing slots alone.
- Fixed rust tint hiding Solafite plating. Entering water now cleans the held weapon, and each swing removes 20 percentage points of rust by default.
- Added `fly on` and `fly off` with autocomplete support for Improved Debug Console.
- Added multiplayer version checks. If a player has a different version or fails to respond within 20 seconds, the mod logs the reason and disables itself for the session on builds that support the check.

## 1.0.2

- Fixed an item spawning error on standalone RedLoader that could stop several features for the rest of the session, including rabbit hide drops, cannibal loot and shark bait.
- Tennis rackets now appear flat on nearby golf cart roofs and stay in place until collected. Approaching a cart or teleporting to one triggers the same check.
- Dropped bone weapons become collectible sooner. Brute Club drops now depend on the weapon model, so more cannibal variants can drop them.
- Fixed helicopters sitting idle before takeoff and a delay of up to 25 seconds before a grounded wreck exploded and spawned loot.
- Replaced the floating yellow lid at helicopter crash sites with a full lootable storage crate.

## 1.0.1

- Fixed rabbits failing to drop Rabbit Hide when skinned.
