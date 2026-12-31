#!/usr/bin/env bash
# Downloads the SAT's CFDI 4.0 schemas and cadena original stylesheets, and generates the C# classes.
# The copies in cfdi40/ differ from the originals in two ways:
#   - catCFDI.xsd and catPagos.xsd have no catalog values, so each catalog becomes a string instead of a huge enum
#   - the imports in cfdv40.xsd and Pagos20.xsd, and the includes in cadenaoriginal_4_0.xslt point to the local files
set -euo pipefail
cd "$(dirname "$0")/.."

sat=https://www.sat.gob.mx/sitio_internet/cfd
schemas=schemas/cfdi40
output=src/Lunair.Cfdi.Service/Infrastructure/TaxAuthority/Cfdi40
namespace=Lunair.Cfdi.Service.Infrastructure.TaxAuthority.Cfdi40

tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

curl -fsSL --proto "=https" "$sat/4/cfdv40.xsd" -o "$tmp/cfdv40.xsd"
curl -fsSL --proto "=https" "$sat/catalogos/catCFDI.xsd" -o "$tmp/catCFDI.xsd"
curl -fsSL --proto "=https" "$sat/tipoDatos/tdCFDI/tdCFDI.xsd" -o "$tmp/tdCFDI.xsd"
curl -fsSL --proto "=https" "$sat/Pagos/Pagos20.xsd" -o "$tmp/Pagos20.xsd"
curl -fsSL --proto "=https" "$sat/catalogos/Pagos/catPagos.xsd" -o "$tmp/catPagos.xsd"

mkdir -p "$schemas" "$output"
for file in cfdv40.xsd Pagos20.xsd; do
  sed -E 's#schemaLocation="http[^"]*/([^/"]+)"#schemaLocation="\1"#' "$tmp/$file" > "$schemas/$file"
done
for file in catCFDI.xsd catPagos.xsd; do
  grep -v '<xs:enumeration' "$tmp/$file" > "$schemas/$file"
done
cp "$tmp/tdCFDI.xsd" "$schemas/tdCFDI.xsd"

curl -fsSL --proto "=https" "$sat/4/cadenaoriginal_4_0/cadenaoriginal_4_0.xslt" -o "$tmp/cadenaoriginal_4_0.xslt"
mkdir "$tmp/xslt"
sed -nE 's#.*include href="https?://([^"]+)".*#https://\1#p' "$tmp/cadenaoriginal_4_0.xslt" |
  xargs curl -fsSL --proto "=https" --parallel --parallel-max 6 --fail-early --output-dir "$tmp/xslt" --remote-name-all
sed -E 's#include href="http[^"]*/([^/"]+)"#include href="\1"#' "$tmp/cadenaoriginal_4_0.xslt" > "$tmp/xslt/cadenaoriginal_4_0.xslt"
rm -rf "$schemas/xslt"
mv "$tmp/xslt" "$schemas/xslt"

dotnet tool restore > /dev/null
dotnet xscgen \
  --output "$tmp" \
  --namespaceFile "$schemas/namespaces.txt" \
  --nullable --order --netCore --compactTypeNames \
  --complexTypesForCollections- --description- --debuggerStepThrough- --commandArgs- \
  "$schemas/cfdv40.xsd"   # Pagos20.xsd is only for validation: PaymentXmlMapper builds that part directly
mv "$tmp/$namespace.cs" "$output/Comprobante.cs"
