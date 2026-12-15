# Phase 7: RO1 Equipment Window (Alt+E) — Context

**Status:** not started (future). Requested by the user on 2026-12-15 with the mockup [07-mockup.png](07-mockup.png).
**Depends on:** Phase 4 (bag, wear/take off/drop bridge, commits 9885e68, cfbbb8a, 98302ef).
Absorbs the handoff `.planning/handoffs/2026-12-15-ro1-bag-drag-discard.md` (drag out of the bag, hide "Encantar").

## What the user wants

Alt+E opens the equipment window as in the mockup: the character in the middle, 5 slots on each side, each slot with
the item icon, its name and its refine (`+12 Memorável Vingança`). Tabs on top: **Equip**, **Especial** (costumes),
**Título**. A "Preset 1" selector stays.

Mockup slots (left / right), read as the 10 RO1 wear positions (rAthena `equip_pos`):

| Left | RO1 position | Right | RO1 position |
|---|---|---|---|
| Memorável Vingança +12 | HEAD_TOP 0x100 | Orelhas de Fafnir | HEAD_LOW 0x001 |
| Máscara de Fafnir | HEAD_MID 0x200 | Colete Ilusional A +10 | ARMOR 0x010 |
| Gélida Ilusional +9 (dagger) | HAND_R 0x002 | Gélida Ilusional +9 | HAND_L 0x020 |
| Motor Ilusional +9 | ACC_L 0x080 *(inferred from the picture)* | Bota Temporal Sorte +10 | SHOES 0x040 |
| Turbina Ilusional B | GARMENT 0x004 *(inferred)* | Luva da Sorte | ACC_R 0x008 |

The exact side of each slot is the user's to confirm in discuss-phase; the set of 10 is fixed by RO1.

## Decisions (user, 2026-12-15)

**Art.** No new art is drawn or modelled for this phase:
- **Window** (frame, tabs, slots, buttons, empty-slot silhouettes): reuse the RO3 client's own UI sprites; the hook
  only rearranges them.
- **Item icons**: use the most similar RO3 icon when one exists (a dagger for a dagger, as `HybridInventory.FitPart`
  already does for the stand-in piece); otherwise convert the RO1 client's own icon for that item. RO1 icons come from
  the user's own RO1 client, for the user's personal use only: they are Gravity's art, so they are **never committed
  to git and never shipped** in a release or `prebuilt/` (load them from a local folder under `<DataDir>`).
- **3D model**: only pieces the RO3 client already has (closest match by a mapping table, *inferred*). An RO1 item with
  no similar RO3 piece shows in the window only, not on the character. New 3D models would need a Unity 3D artist and
  are out of scope.

## Where we are today (end of Phase 4)

- RO3's window has 8 grids (EquipGridType 1–7 + appearance); there is **no headgear grid**, so worn RO1 headgear is
  invisible. Worn gear is shown by an RO3 stand-in piece of the same part (`HybridInventory.FitPart`), so names are
  RO3's ("Anel", "Adaga"), not RO1's, and refine is not shown.
- Equip/unequip/drop go through rAthena already (31400 → `0x0998`/`0x00AB`, 31327 → `0x0363`).
- Dragging out of the bag does nothing (the RO3 client sends no message), and the item menu shows RO3-only actions.

## Requirements

- **EQW-01** The window shows all 10 RO1 slots; empty slots show the RO1 slot silhouette.
- **EQW-02** Each worn item shows its RO1 name (rAthena item name, pt-BR when available) and `+N` refine (from the
  `0x0B0A` equip list `refine` field, to confirm in 07-01), and cards on hover.
- **EQW-03** Equip by double click or drag onto a slot, unequip by double click or drag off; rAthena decides, its
  refusal reason is shown (`0x0999` result 1 level / 2 fail).
- **EQW-04** Drag from the bag onto the world drops the item (stacks ask the amount, as RO1); onto a window: nothing.
- **EQW-05** RO3-only actions hidden in hybrid mode (Encantar, Fusão e desmonte, appearance/fashion plans); the
  Especial tab lists RO1 costume slots (0x400–0x2000 range, PACKETVER 20200401) or is hidden if rAthena has none.

## Plan outline (to be written as PLAN.md by Gemini, `/gsd-plan-phase 7`)

| Plan | Content | Executor |
|---|---|---|
| 07-01 | Research: the client equipment UI (prefab, Lua controller, grid widgets, drag component, item menu builder), what a `ClientHooks` patch can add (new slot widgets vs. relabel the 8 existing + 2 new), and the rAthena refine/card/name fields in the equip list. Writes 07-RESEARCH.md. | claude |
| 07-02 | Server: carry RO1 slot, name, refine and cards to the client (extend the hybrid 5007/5009 sync or a small hybrid side message the hook reads), RO1 item names table (`item_names.json`, shared with 05-01 `ResolveName`). | claude (wire) + gemini (names table, tests) |
| 07-03 | Client hooks: 10-slot layout with names and `+N`, drag-to-slot / drag-off, drag-out-of-bag → 31327, hide RO3-only actions; rebuild `ClientTools` and `prebuilt/client` (+ `source.sha256`). Live check with the user. | claude |
| 07-04 | Headgear on the 3D model (RO1 headgear view id → existing RO3 appearance piece table, *inferred*; no new models), RO1→RO3 icon table + local RO1 icon converter (see Decisions), loopback tests, docs (`docs/systems/hybrid-equipment.md`), phase closure. | gemini |

## Risks

- The client UI is obfuscated Lua (bytecode); hooks can only reassign tables and use C# delegates (see
  `src/Ro3Emu.ClientHooks/LuaPatches.cs`). Adding new slot widgets may need cloning existing ones at runtime — 07-01
  decides if that is possible before 07-03 is planned in detail.
- RO3 has no headgear models for most RO1 headgear; the window can show them even when the 3D model cannot.
- A client update from the official launcher would remove the hooks (see the user's note: do not run RO3Launcher).
