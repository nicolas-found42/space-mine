# Data mods

Create a folder named `Mods` next to the campaign save file. Save the example below as `Mods/long-haul.json` in UTF-8. Open **Data Mods** from campaign setup or Settings, select **long-haul** and restart. The station now offers a Light frame in Fittings under Hold. The Swift rig replaces the Wren, and ore uses a base price of 18 credits. Local demand still affects actual bids.

```json
{
  "Version": 1,
  "Id": "long-haul",
  "Modules": [
    {
      "Slot": "Hold",
      "Name": "Light frame",
      "Price": 110,
      "Mass": 7,
      "Draw": 0,
      "Heat": 0,
      "Rating": 12,
      "Effect": "Adds 12 t of cargo"
    }
  ],
  "Hulls": [
    { "Hull": "Rig", "Name": "Swift rig", "Price": 390, "HullPoints": 120, "Cargo": 24 }
  ],
  "Prices": { "Ore": 18 }
}
```

One pack can be active at a time. The game reads files at startup. The selected ID is stored in `Mods/enabled.txt`. **Disable Mods** returns to the standard save on the next launch. Selecting another pack leaves the current session and its autosaves in the original slot.

Each pack gets its own slot, such as `campaign.save.json.long-haul`. Keep an exact copy of the pack with backups. A save records the pack ID and SHA-256 of the entire file, including whitespace. If the file changes, restore the original to reopen that campaign. To experiment with different values, use a new ID and start another campaign. A missing or invalid selection leaves its slot untouched and opens the standard slot. Designs that include modded parts also require the matching file.

## File rules

The game accepts data files up to 64 KiB. Include all five top-level fields, using empty arrays or an empty price object for categories you leave unchanged. Provide at least one change. Unknown fields and duplicate JSON keys are rejected. IDs contain 1–24 lowercase ASCII letters, digits or hyphens. Duplicate pack IDs are skipped.

* Add up to 16 modules. Use unique names and printable ASCII names and effects of 1–32 characters. Price ranges from 1 to 5,000, mass from 1 to 100, draw from 0 to 100 and heat from −10 to 100. Ratings start at 1. The maximum is 400 for Drive, 60 for Beam, 100 for Hold, 200 for Core or Shield and 2,000 for Scanner. Power, slot and cargo checks still apply when fitting.
* Replace each hull class at most once. The available classes are Rig, Miner, Hauler, Escort, Frigate, Capital, Surveyor, Dredger and Lighter. The variant keeps the class's crew, material requirements, hardpoints, mass and artwork. Choose a unique name, a price of 1–10,000, hull points of 50–1,500 and cargo capacity of 20–500.
* Base prices can range from 1 to 500 credits for Ore, Silica, Ice, Alloy, Cells and Relics. Custom economies can change campaign difficulty considerably.

Custom Beam modules use the starter cutter’s single emitter in [the fitting preview and in flight](../research/media/mod-beam.png). The module keeps its own name, rating, mass, power draw and heat when you save and reload.
