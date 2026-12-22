# CraftingTweaks

Torpedia code mod for the window of crafting devices (fabricator, crafting benches, cooker, stove, ...), needs
[TorpediaML](https://github.com/TorpediaML/TorpediaML).

- The window is resizable. The job list shows as many rows as fit instead of at most 4. The game remembers the size, and
  the reset size button in the title bar restores the default, which is also the smallest size.
- **Copy** puts the job list (recipe, mode, amount, active) into the clipboard as text.
- **Paste** replaces the job list with the one in the clipboard, on the same or any other device. Jobs the device cannot
  make are left out. If none is left, or the clipboard holds no job list, the current list stays.

The text is the XML of the game's save files, so the `AllOtherTasks` element of a device in a save can be pasted as well:

```xml
<AllOtherTasks>
  <ManufacturingTaskData>
    <PrefabName>Bandage</PrefabName>
    <IsActive>true</IsActive>
    <Count>10</Count>
    <Mode>UntilStocked</Mode>
  </ManufacturingTaskData>
</AllOtherTasks>
```

`Mode` is `Make`, `UntilStocked` or `Forever`. `Count` is the number of batches for `Make` and of items for
`UntilStocked`. Other elements are ignored.

## Install

Extract `crafting-tweaks-<version>.zip` into the game's mods folder, `Documents\My Games\Torpedia\Mods`
(`~/Documents/My Games/Torpedia/Mods` on Linux), so that it holds `CraftingTweaks\mod.toml`. Then enable it in the
game's mod list and start the game through TorpediaML.

## Licence

MIT, see [LICENSE](LICENSE).
