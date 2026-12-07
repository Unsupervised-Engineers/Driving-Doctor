# HANDOFF index — Dark Road

| File | What |
|---|---|
| `00_DESIGN.md` | Game design (story, split-attention combat, forest stealth, lab finale, controls) |
| `01_CONTRACTS.md` | File ownership per agent + exact public APIs + hard rules (no cross-folder edits) |
| `NOTES_<Agent>.md` | Written by each agent when done: files, API, gaps, tuning |

## Ownership map
| Folder | Owner |
|---|---|
| `Assets/Scripts/Core/` | Lead (integration) |
| `Assets/Scripts/World/` | World agent |
| `Assets/Scripts/Car/` | Car agent |
| `Assets/Scripts/Ghost/` | Ghost agent |
| `Assets/Scripts/OnFoot/` | OnFoot agent |
| `Assets/Scripts/Lab/` | Lab agent |
| `Assets/Scripts/Presentation/`, `Assets/Editor/` | Presentation agent |
| `Assets/Resources/TitleScreen.png`, `Art/Title/` | Blender agent |
| `Assets/Art/` (Poly Haven CC0 textures + HDRI) | Lead |

## Integration (lead)
- `tools/unity.sh setup` -> HDRP asset, materials, volume profile, Main scene (batch mode)
- `tools/unity.sh compile` -> compile check, prints `error CS` lines
- `tools/unity.sh build` -> `Builds/DarkRoad.exe`
- Run: `Builds/DarkRoad.exe` (add `-skipintro` to jump straight into driving)
