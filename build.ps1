# Builds out\x64\PerfLimiter.exe, out\arm64\PerfLimiter.exe and out\x86\PerfLimiter.exe from the same source; out\PerfLimiter.exe is the x64 one.
# -Only x64 builds one of them. -Checks builds the test program for the same processors too: out\checks\<processor>\Checks.exe.
# Needs the .NET SDK 9 or later: https://dotnet.microsoft.com/download
param([ValidateSet('x64', 'arm64', 'x86')][string[]]$Only = @('x64', 'arm64', 'x86'), [switch]$Checks)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$machines = @{ x64 = 0x8664; arm64 = 0xAA64; x86 = 0x14C }; $names = @{ x64 = 'amd64'; arm64 = 'arm64'; x86 = 'x86' }
# What the file itself says: its head and its manifest must both name the processor it was built for.
function Test-Processor($file, $arch) {
  $b = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $file)); $is = [BitConverter]::ToUInt16($b, [BitConverter]::ToInt32($b, 0x3C) + 4)
  if ($is -ne $machines[$arch]) { throw ('{0} is for another processor: 0x{1:X4}' -f $file, $is) }
  if (![Text.Encoding]::ASCII.GetString($b).Contains("processorArchitecture=`"$($names[$arch])`"")) { throw "$file has the manifest of another processor" }
}
foreach ($arch in $Only) {
  dotnet build PerfLimiter.csproj -c Release -nologo -v q "-p:BuildArch=$arch" -o "out\app\$arch"
  if ($LASTEXITCODE) { throw "The $arch build failed" }
  New-Item "out\$arch" -ItemType Directory -Force | Out-Null
  Copy-Item "out\app\$arch\PerfLimiter.exe" "out\$arch\PerfLimiter.exe" -Force
  Test-Processor "out\$arch\PerfLimiter.exe" $arch
  Write-Host "Created out\$arch\PerfLimiter.exe $((Get-Item "out\$arch\PerfLimiter.exe").VersionInfo.ProductVersion)"
  if ($Checks) {
    dotnet build tests\Checks.csproj -c Release -nologo -v q "-p:BuildArch=$arch" -o "out\checks\$arch"
    if ($LASTEXITCODE) { throw "The $arch test program does not build" }
    Test-Processor "out\checks\$arch\Checks.exe" $arch
  }
}
if ($Only -contains 'x64') {
  Copy-Item out\x64\PerfLimiter.exe out\PerfLimiter.exe -Force
  if ($Checks) { Copy-Item out\checks\x64\Checks.exe out\checks\Checks.exe -Force }
}
