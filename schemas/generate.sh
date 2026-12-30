#!/usr/bin/env bash
# Downloads the SAT's CFDI 4.0 schemas and generates the C# classes from them.
# The copies in cfdi40/ differ from the originals in two ways:
#   - catCFDI.xsd has no catalog values, so each catalog becomes a string instead of a huge enum
#   - the imports in cfdv40.xsd point to the local files
set -euo pipefail
cd "$(dirname "$0")/.."

sat=https://www.sat.gob.mx/sitio_internet/cfd
schemas=schemas/cfdi40
output=src/Lunair.Cfdi.Service/Infrastructure/TaxAuthority/Cfdi40
namespace=Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

curl -fsSL "$sat/4/cfdv40.xsd" -o "$tmp/cfdv40.xsd"
curl -fsSL "$sat/catalogos/catCFDI.xsd" -o "$tmp/catCFDI.xsd"
curl -fsSL "$sat/tipoDatos/tdCFDI/tdCFDI.xsd" -o "$tmp/tdCFDI.xsd"

mkdir -p "$schemas" "$output"
sed -E 's#schemaLocation="http[^"]*/([^/"]+)"#schemaLocation="\1"#' "$tmp/cfdv40.xsd" > "$schemas/cfdv40.xsd"
grep -v '<xs:enumeration' "$tmp/catCFDI.xsd" > "$schemas/catCFDI.xsd"
cp "$tmp/tdCFDI.xsd" "$schemas/tdCFDI.xsd"

dotnet tool restore > /dev/null
dotnet xscgen \
  --output "$tmp" \
  --namespace "http://www.sat.gob.mx/cfd/4=$namespace" \
  --namespace "http://www.sat.gob.mx/sitio_internet/cfd/catalogos=$namespace" \
  --namespace "http://www.sat.gob.mx/sitio_internet/cfd/tipoDatos/tdCFDI=$namespace" \
  --nullable --order --netCore --compactTypeNames \
  --complexTypesForCollections- --description- --debuggerStepThrough- --commandArgs- \
  "$schemas/cfdv40.xsd"
mv "$tmp/$namespace.cs" "$output/Comprobante.cs"
