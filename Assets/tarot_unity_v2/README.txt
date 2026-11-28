TAROT DECK V2 - UNITY OBJ EDITION
================================
9 core cards + 4 alternate fronts + 1 blank mesh. All 14 OBJ models have MTL files, front PNGs and a shared back. 15 PNGs and 15 editable SVGs including blank and back.

This revision keeps the original frame, typography, palette, UVs and mesh. Death and Emperor originals and blank/back assets are unchanged. All new motifs are geometric vector artwork, independent of gameplay effects. The bottom dot is unchanged; effect icons and descriptions should live in dynamic UI, not in the textures.

VARIANTS (same Arcana ID, not additional gameplay cards)
lovers / lovers_rings: mirrored profiles / interlocking rings
magician / magician_hand: wand / raised hand
 death / death_scythe: original / scythe and eclipse
 emperor / emperor_throne: original / throne and sceptre

INSTALL
1. Copy the tarot_unity_v2 folder into Assets. Keep models/ and textures/ as siblings. No GLB importer required.
2. Select the folder in the Project window, then Assets > Tarot > Build V2 Textured Card Prefabs. The helper is independent of the V1 class/menu and supports Built-in/URP. It will not overwrite existing prefabs/materials. It has not been run inside Unity.
3. If necessary assign front texture <card>.png, back.png and dark bronze edge material manually. OBJ/MTL cannot embed Unity shader assignments. The existing Tarot foil shader can be used as before.
4. Keep SVGs outside Assets if you do not need Unity's SVG importer. They are source artwork for editing in a vector editor, not required for the OBJ models.

Original model geometry: 160 triangles, width 0.18 m, height 0.29 m, thickness 0.004 m, centered pivot, source +Z front, Y up. Three material slots (front/back/edge). Texture dimensions 900 x 1450. Original mesh geometry and UVs preserved. Unity may change axis conventions during import.

PREVIEWS: preview.png core deck; variations.png side-by-side choices.
