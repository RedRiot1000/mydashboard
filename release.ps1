# Publie une nouvelle version. Deux façons de décrire ce qu'elle change :
#   1) écrire la section « ## 1.2.3 — date » dans NOUVEAUTES.md, puis : .\release.ps1 1.2.3
#   2) laisser le script l'écrire : .\release.ps1 1.2.3 "Première chose; Deuxième chose"
# Les applis installées la téléchargent toutes seules au prochain lancement
# et affichent ces nouveautés à l'accueil.
param([Parameter(Mandatory = $true)][string]$Version, [string]$Notes = "")
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version attendue au format 1.2.3" }

# --- Historique des mises à jour
$utf8 = New-Object Text.UTF8Encoding $false
$hfile = Join-Path $here 'NOUVEAUTES.md'
$hist = [IO.File]::ReadAllText($hfile, [Text.Encoding]::UTF8)
$pattern = '(?m)^## ' + [regex]::Escape($Version) + '\b'
if ($hist -notmatch $pattern) {
    if ($Notes.Trim() -eq "") {
        throw "Dis ce que fait la version $Version : .\release.ps1 $Version `"chose 1; chose 2`" (ou écris sa section dans NOUVEAUTES.md)"
    }
    $date = (Get-Date).ToString('d MMMM yyyy', [Globalization.CultureInfo]'fr-FR')
    $items = ($Notes -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne '' } | ForEach-Object { "- $_" }) -join "`r`n"
    $section = "## $Version — $date`r`n$items`r`n`r`n"
    $i = $hist.IndexOf("`n## ")
    if ($i -ge 0) { $hist = $hist.Insert($i + 1, $section) } else { $hist = $hist.TrimEnd() + "`r`n`r`n" + $section }
    [IO.File]::WriteAllText($hfile, $hist, $utf8)
    Write-Host "NOUVEAUTES.md : section $Version ajoutée."
}

# --- Numéro de version
$vfile = Join-Path $here 'src\Version.cs'
$v = [IO.File]::ReadAllText($vfile)
$v = $v -replace 'AssemblyVersion\("[^"]*"\)', "AssemblyVersion(`"$Version`")" `
        -replace 'AssemblyFileVersion\("[^"]*"\)', "AssemblyFileVersion(`"$Version`")" `
        -replace 'Version = "[^"]*"', "Version = `"$Version`""
[IO.File]::WriteAllText($vfile, $v, $utf8)

& (Join-Path $here 'build.ps1')

# git écrit ses avertissements sur stderr : ce ne sont pas des erreurs
$ErrorActionPreference = 'Continue'

$m = [regex]::Match($hist, '(?ms)^## ' + [regex]::Escape($Version) + '\b[^\n]*\n(.*?)(?=^## |\z)')
$body = if ($m.Success) { $m.Groups[1].Value.Trim() } else { $Notes }
git add -A
git commit -m "Version $Version" -m $body | Out-Null
git tag "v$Version"
git push origin HEAD --tags
Write-Host "Envoyé : GitHub compile et publie v$Version dans 1 à 2 minutes (onglet Actions du dépôt)."
