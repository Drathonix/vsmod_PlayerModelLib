# 1.26.3 for 1.22.0-1.22.8
* Fixed a bug with the HasTrait method which broke some functionality.

# 1.26.2 for 1.22.0-1.22.7
* Implemented a new system for trait stat calculation "TraitStatsSystem" for developers to hook into. Primary needed for Traits and Classes Lib compatibility.

# 1.26.1 for 1.22.0-1.22.7
* Backported the logging suppression feature added in 1.26.0-pre.1 to this version.
* Fixed a bug caused by rare multithreading scenarios which would crash the game when attempting to tesselate the client's model. [Thanks to SiiMeR for releasing this patch originally.](https://mods.vintagestory.at/show/mod/82118)