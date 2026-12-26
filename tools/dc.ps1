$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
# Stays when the shared runner is missing, so that a check that did not run fails.
$global:LASTEXITCODE = 2
& 'C:\Dev\Windows-check\tools\InvokeWindowsProjectCheck.ps1' -Root $projectRoot -Check dependency @args
exit $LASTEXITCODE
