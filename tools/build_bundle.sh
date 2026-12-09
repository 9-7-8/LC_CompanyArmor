#!/bin/sh
# Builds the companyarmor asset bundle in Company R&D's Unity project (Assets/CompanyArmor, kept out of that repo's git by
# its .git/info/exclude) and copies it to src/CompanyArmor/Assets/companyarmor. Run: sh tools/build_bundle.sh
set -e
R="$(cd "$(dirname "$0")/.." && pwd)"; cd "$R"
U="$R/../lethal-company/unity-project"
rm -rf "$U/Assets/CompanyArmor" "$U/Assets/CompanyArmor.meta" "$U/ArmorBuild"
mkdir -p "$U/Assets/CompanyArmor/Editor" "$U/Assets/CompanyArmor/Pieces"
cp unity/ArmorBundleBuilder.cs "$U/Assets/CompanyArmor/Editor/"
for d in unity-assets/Pieces/*/; do
  n=$(basename "$d"); mkdir -p "$U/Assets/CompanyArmor/Pieces/$n"; cp "$d/$n.fbx" "$d/$n.png" "$U/Assets/CompanyArmor/Pieces/$n/"
done
"/c/Program Files/Unity/Hub/Editor/2022.3.62f2/Editor/Unity.exe" -batchmode -projectPath "$(cygpath -w "$U")" \
  -executeMethod ArmorBundleBuilder.Build -quit -logFile "$(cygpath -w "$U/armor-build.log")" || true
if ! grep -q "ARMOR BUNDLE OK" "$U/armor-build.log"; then grep -E "error|Exception" "$U/armor-build.log" | head -20; echo "BUNDLE FAILED"; exit 1; fi
mkdir -p src/CompanyArmor/Assets
cp "$U/ArmorBuild/companyarmor" src/CompanyArmor/Assets/companyarmor
cat "$U/ArmorBuild/build-report.txt"
ls -la src/CompanyArmor/Assets/companyarmor
