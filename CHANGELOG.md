# 1.26.5-pre.3 for 1.23.0-pre.3-5
* Fixes a crash caused by a race condition in pre.3 (Huge thanks to [shalun69](https://mods.vintagestory.at/show/user/6C85D276FAB5CDA18880) for their work on the initial PR)
* Implemented a new system for trait stat calculation "TraitStatsSystem" for developers to hook into. Primary needed for Traits and Classes Lib compatibility. (Forward ported from master)
* Disabled Nadiya hair styling for now since it just crashes you.
  