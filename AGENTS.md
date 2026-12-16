# Main mod guidance

- Keep BaseLib and STS2-RitsuLib as runtime dependencies. The default editor/export runtime is Godot 4.5.1 Mono.
- The rewrite does not need to load or migrate saves from older mod versions. Do not add compatibility code or retain content solely for old saves. Preserve saving and loading for runs started with the rewrite.
- Do not invoke Godot, export a PCK, or create a distributable until the user explicitly requests packaging ("打包"). Source-only `dotnet build` is allowed; use `-p:SkipModOutputCopy=true` when validation should leave delivered DLL/PDB files untouched.
- For packaging, read [.agents/skills/hbrgo-packaging/SKILL.md](.agents/skills/hbrgo-packaging/SKILL.md). Follow the user's current version instruction, including "版本号不变", and leave an unchanged SoundPack alone.
- Read and validate only the areas affected by the task. Continue through implementation and appropriate checks without stopping merely at a first draft; distinguish source/build validation from an actual in-game test.
- In localization, show gained/lost energy with the matching number of vanilla-style energy icons, such as BaseLib SimpleLoc `[E]` and `[EE]`, instead of plain numeric energy text.
- Default new card portraits to `images/packed/card_portraits/hbrgo_saki/memory_corridor_hbrgo_saki.png` unless the user provides another image.
- For new artwork or redraws, start from the written brief and designated design or style references. Only use a previous image as the base for a redraw when the user explicitly asks to do so.
- Use an isolated worktree for new implementation tasks by default. Start from the current accepted source state, including relevant uncommitted fixes; keep the primary checkout for integration and releases. Do not reuse the old `test` worktree without checking its branch and changes.
- `.worktreeinclude` supplies the four ignored runtime dependency assemblies to local Codex-managed worktrees. For manually created worktrees, copy those files or use the existing assembly-path build parameters. Keep `.godot/`, `bin/`, `obj/`, and `build/` separate per checkout.
- Private development belongs to `ArthornY/HBRGOSakiMod-dev`: push development branches only to the `private` remote and set their branch-specific `pushRemote` accordingly. Keep the public `origin` and `main` unchanged; publishing development commits there requires an explicit user request.
