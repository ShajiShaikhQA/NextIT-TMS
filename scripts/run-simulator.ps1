<#
  Runs the NextIT device simulator on this PC for a demo.

  First time on a new PC (PowerShell):
    winget install --id Git.Git -e
    winget install --id OpenJS.NodeJS.LTS -e
    # close and reopen PowerShell, then:
    git clone https://github.com/ShajiShaikhQA/NextIT-TMS.git
    cd NextIT-TMS
    powershell -ExecutionPolicy Bypass -File scripts\run-simulator.ps1

  Options:
    -Version simulator-v0.7.1   run a specific release (default: latest main)
    -WithMockServer             also start the mock ADMS server on port 7082
    -Port 4200                  port for the simulator
#>
param(
  [string]$Version = "",
  [switch]$WithMockServer,
  [int]$Port = 4200
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function Need($cmd, $hint) {
  if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) {
    Write-Host "Missing: $cmd. Install it with: $hint" -ForegroundColor Red
    exit 1
  }
}
Need git  "winget install --id Git.Git -e"
Need node "winget install --id OpenJS.NodeJS.LTS -e"

Set-Location $root
Write-Host "Getting the latest code..." -ForegroundColor Cyan
git fetch --tags --quiet
if ($Version) { git checkout --quiet $Version } else { git checkout --quiet main; git pull --quiet }

Set-Location "$root\src\Simulator"
Write-Host "Installing packages (first run takes a few minutes)..." -ForegroundColor Cyan
npm ci --no-audit --no-fund

if ($WithMockServer) {
  Write-Host "Starting mock ADMS server on http://localhost:7082 ..." -ForegroundColor Cyan
  Start-Process powershell -ArgumentList "-NoExit", "-Command", "node `"$root\tools\mock-adms\server.mjs`""
}

Write-Host "Starting the simulator on http://localhost:$Port ..." -ForegroundColor Green
npx ng serve --port $Port --open
