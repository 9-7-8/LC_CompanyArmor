#!/bin/sh
# Makes every worn piece: model-sources/<model> -> clean GLB (tools/blender_clean_piece.py) -> one mesh, one 512 px texture,
# FBX (tools/blender_bake_prop.py) in unity-assets/Pieces/<Name>/. Run from anywhere: sh tools/make_pieces.sh [Name ...]
set -e
R="$(cd "$(dirname "$0")/.." && pwd)"; cd "$R"
B="/c/Program Files/Blender Foundation/Blender 4.4/blender.exe"
W="$(cygpath -m "$R")"
mkdir -p work/clean unity-assets/Pieces
# Name | source folder | recipe | max triangles
PIECES='
Melange|melange-vest|{"keep":[1],"swap":{"_DIF":"WORK/melange-nologo-DIF.png"}}|3700
SciFiChest|scifi-chest|{}|5000
Avacynian|avacynian-knight|{}|5000
BodyArmor|body-armor|{}|3500
SciFiClothing|scifi-clothing|{"xmax":0.3}|6000
Spartan|spartan|{"keep":[4,7,8],"zmin":1.65}|6000
DivingHarness|diving-harness|{}|5000
Boot|combat-boot|{"xlo":0.0}|2400
Claw|claws|{"keep":[0]}|2500
'
echo "$PIECES" | while IFS='|' read -r name folder recipe tris; do
  [ -z "$name" ] && continue
  if [ $# -gt 0 ] && ! echo " $* " | grep -q " $name "; then continue; fi
  # a source is a model-sources/ folder, or a prepared file (the vest without its logo: python -I tools/melange_nologo.py first)
  recipe=$(echo "$recipe" | sed "s|WORK/|$W/work/|g")
  if [ -f "$folder" ]; then srcpath="$W/$folder"; else srcpath="$W/model-sources/$folder/$(ls model-sources/$folder/ | grep -v source.txt | head -1)"; fi
  "$B" -b --factory-startup --disable-autoexec -P "$W/tools/blender_clean_piece.py" -- "$srcpath" "$W/work/clean/$name.glb" "$recipe" 2>&1 | grep -E "^CLEAN|^SWAP|Error|Traceback" || true
  "$B" -b --factory-startup --disable-autoexec -P "$W/tools/blender_bake_prop.py" -- "$W/work/clean/$name.glb" "$W/unity-assets/Pieces/$name" "$name" 1.0 "$tris" - "${PX:-512}" 2>&1 | grep -E "^PROP|Error|Traceback" || true
done
