#!/usr/bin/env bash
# Downloads the Poly Haven textures (CC0) that MAIN PUPPET SCENE's walls, shelves and floor use.
# They were never committed (about 110 MB, and EXR isn't in LFS), so a fresh checkout renders
# those surfaces white. build_quest.sh runs this; it only downloads what's missing.
#
#   unity/tools/fetch_textures.sh
set -euo pipefail
cd "$(dirname "$0")/../PUPPET_Unity/Assets"

FILES=(
  "Materials/painted_concrete_02_4k.blend/textures/painted_concrete_02_diff_4k.jpg"
  "Materials/painted_concrete_02_4k.blend/textures/painted_concrete_02_disp_4k.png"
  "Materials/painted_concrete_02_4k.blend/textures/painted_concrete_02_nor_gl_4k.exr"
  "Materials/painted_concrete_02_4k.blend/textures/painted_concrete_02_rough_4k.exr"
  "plastered_wall_04_4k.blend/textures/plastered_wall_04_diff_4k.jpg"
  "plastered_wall_04_4k.blend/textures/plastered_wall_04_disp_4k.png"
  "plastered_wall_04_4k.blend/textures/plastered_wall_04_nor_gl_4k.exr"
  "plastered_wall_04_4k.blend/textures/plastered_wall_04_rough_4k.exr"
  "plastered_wall_04_4k 1.blend/textures/plastered_wall_04_diff_4k.jpg"
  "plastered_wall_04_4k 1.blend/textures/plastered_wall_04_disp_4k.png"
  "plastered_wall_04_4k 1.blend/textures/plastered_wall_04_nor_gl_4k.exr"
  "plastered_wall_04_4k 1.blend/textures/plastered_wall_04_rough_4k.exr"
)

for path in "${FILES[@]}"; do
  [ -s "$path" ] && continue
  f=$(basename "$path")
  ext="${f##*.}"
  asset=$(echo "$f" | sed -E 's/_(diff|disp|nor_gl|rough)_4k\..*$//')
  echo "fetching $path"
  curl -fsSL -o "$path.part" "https://dl.polyhaven.org/file/ph-assets/Textures/$ext/4k/$asset/$f"
  mv "$path.part" "$path"
done
echo "Poly Haven textures present."
