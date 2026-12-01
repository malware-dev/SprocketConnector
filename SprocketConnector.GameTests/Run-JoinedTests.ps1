<#
    Runs Connector Exchange's joined tests: a game client joined to a local dedicated server, against the mod as built from
    this repository. The server's part places the grids and checks what reached it; the client's part works the mod as a
    player does (JoinedServerGameTest, JoinedClientGameTest).

    1. Refuses to run while Space Engineers or its dedicated server is running: neither is ever closed by this script.
    2. Puts back the client's Workshop copy of the mod an earlier run left swapped, where one did.
    3. Builds the test plugin and packs the mod into the run's own folder.
    4. Puts the build over the server's copy of the Bleeding Edge item, and over the client's Workshop copy, which a joining
       client loads from (the game refuses unpublished mods to a client joining a server). The client's copy is backed up
       first and put back at the end, however the run ends.
    5. Starts the server on a fresh copy of -World in phase "joined", waits for it to take players, and starts the client
       through SevrLoader, which joins it. Either one not finished by -TimeoutSeconds is stopped: only the ones started here.
    6. Prints both reports. The exit code is 0 when every check in both passed.

    The client takes the screen: run it only while Mal is away from the computer, under the workbench's lease (mode joined).
    The server instance must have run once on a world naming the item, so it holds a copy (Run-GameTests.ps1 -Mode Server).
#>
param(
    [string]$World = 'E:\Data\sprocketconnector-gametest-worlds\Scenario - Sprocket Connector - Game Test Server',
    [string]$Instance = 'E:\Data\sprocketconnector-ds-test',
    [string]$AppData = 'E:\Data\sprocketconnector-client-test',
    [long]$WorkshopId = 3845156514,
    [string]$Game = 'E:\Steam\steamapps\common\SpaceEngineers',
    [string]$Server = 'E:\Steam\steamapps\common\SpaceEngineersDedicatedServer',
    [string]$Loader = 'D:\Repos\Malforge\SevrLoader\dist\SevrLoader.exe',
    [string]$Address = '127.0.0.1:27021',
    [int]$TimeoutSeconds = 900
)
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path "$PSScriptRoot\.."
$work = Join-Path $AppData 'joined'
New-Item -ItemType Directory -Force $work | Out-Null
$workshop = "E:\Steam\steamapps\workshop\content\244850\$WorkshopId"
$backup = Join-Path $AppData 'workshop-backup'

# 1. Nothing of the game running.
if (Get-Process -Name 'SpaceEngineers', 'SevrLoader', 'SpaceEngineersDedicated' -ErrorAction SilentlyContinue) {
    throw 'Space Engineers or its dedicated server is running; neither is ever closed for a test.'
}

# 2. The client's own copy back, where a run that ended badly left it swapped.
function Restore-Workshop {
    if (-not (Test-Path $backup)) { return }
    robocopy $backup $workshop /MIR /NJH /NJS /NP /NFL /NDL | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Putting the Workshop copy back failed (robocopy $LASTEXITCODE); it is kept in $backup." }
    Remove-Item $backup -Recurse -Force
}
Restore-Workshop

# 3. The plugin, and the mod packed as the game would load it.
$tests = Join-Path $repo 'SprocketConnector.GameTests\SprocketConnector.GameTests.csproj'
dotnet build $tests -c Debug -v q -p:MdkBuildConfiguration=none | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The test plugin did not build.' }
$plugin = (dotnet msbuild $tests -getProperty:TargetPath -p:Configuration=Debug).Trim()
$packer = Get-ChildItem "$env:USERPROFILE\.nuget\packages\mal.mdk2.modpackager" -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+$' -and (Test-Path "$($_.FullName)\tools\win-x64\mdk.exe") } |
    Sort-Object { [version]$_.Name } | Select-Object -Last 1 | ForEach-Object { "$($_.FullName)\tools\win-x64\mdk.exe" }
$pack = Join-Path $work 'pack'
if (Test-Path $pack) { Remove-Item $pack -Recurse -Force }
& $packer pack (Join-Path $repo 'SprocketConnector\SprocketConnector.csproj') -output $pack -configuration Debug -interactive DoNothing | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'The mod did not pack.' }
$packed = Get-ChildItem $pack -Directory | Select-Object -First 1
if ($null -eq $packed) { throw 'The pack wrote no mod folder.' }

function Copy-Folder($from, $to) {
    robocopy $from $to /MIR /XF metadata.mod modinfo.sbmi /NJH /NJS /NP /NFL /NDL | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "Copying $from to $to failed (robocopy $LASTEXITCODE)." }
}

# 4. The build over the server's copy and, once backed up, over the client's.
$serverCopy = Join-Path $Instance "content\244850\$WorkshopId"
if (-not (Test-Path $serverCopy)) { throw "The server has no copy of $WorkshopId at $serverCopy; run Run-GameTests.ps1 -Mode Server once." }
if (-not (Test-Path $workshop)) { throw "The client has no Workshop copy of $WorkshopId at $workshop; subscribe to it once." }
Copy-Folder $packed.FullName $serverCopy
robocopy $workshop $backup /MIR /NJH /NJS /NP /NFL /NDL | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Backing up the Workshop copy failed (robocopy $LASTEXITCODE)." }

$serverReport = Join-Path $work 'report-server.txt'
$clientReport = Join-Path $work 'report-client.txt'
$signals = Join-Path $work 'signals'
$serverProcess = $null
$clientProcess = $null
$began = Get-Date
try {
    Copy-Folder $packed.FullName $workshop

    # 5. A fresh world the server loads, the server, and the client once the server takes players.
    $saved = Join-Path $Instance "Saves\$(Split-Path $World -Leaf)"
    if (Test-Path $saved) { Remove-Item $saved -Recurse -Force }
    New-Item -ItemType Directory -Force $saved | Out-Null
    Copy-Item (Join-Path $World '*') $saved -Recurse
    Get-ChildItem $saved -Filter '*.sbsB5' | Where-Object { Test-Path ([IO.Path]::ChangeExtension($_.FullName, '.sbs')) } | Remove-Item -Force
    $config = Join-Path $Instance 'SpaceEngineers-Dedicated.cfg'
    $xml = [IO.File]::ReadAllText($config)
    $xml = $xml -replace '<LoadWorld>[^<]*</LoadWorld>', "<LoadWorld>$saved\Sandbox.sbc</LoadWorld>"
    # A server takes players only online; private keeps it off the server list.
    [IO.File]::WriteAllText($config, ($xml -replace '<OnlineMode>[^<]*</OnlineMode>', '<OnlineMode>PRIVATE</OnlineMode>'))

    if (Test-Path $signals) { Remove-Item $signals -Recurse -Force }
    New-Item -ItemType Directory -Force $signals | Out-Null
    Remove-Item $serverReport, $clientReport -ErrorAction SilentlyContinue
    $env:SE_GAMETEST_SIGNALS = $signals
    $env:SE_GAMETEST_PHASE = 'joined'
    $env:SE_GAMETEST_REPORT = $serverReport
    $exe = Join-Path $Server 'DedicatedServer64\SpaceEngineersDedicated.exe'
    $serverProcess = Start-Process $exe -ArgumentList '-console', '-path', "`"$Instance`"", '-plugin', "`"$plugin`"" -WorkingDirectory (Split-Path $exe) -WindowStyle Minimized -PassThru

    # The server logs that it is ready once it takes players; three minutes is many times what it takes.
    $ready = $false
    for ($waited = 0; $waited -lt 180 -and -not $ready -and -not $serverProcess.HasExited; $waited += 2) {
        Start-Sleep -Seconds 2
        $log = Get-ChildItem $Instance -Filter 'SpaceEngineersDedicated_*.log' | Where-Object { $_.LastWriteTime -ge $began } | Sort-Object LastWriteTime | Select-Object -Last 1
        $ready = $log -and (Select-String $log.FullName -Pattern 'Game ready' -Quiet)
    }
    if (-not $ready) { throw 'The server did not get ready within three minutes.' }

    $env:SE_GAMETEST_REPORT = $clientReport
    $env:SE_GAMETEST_JOIN = $Address
    $env:SE_GAMETEST_SHOTS = Join-Path $work 'shots'
    $clientProcess = Start-Process $Loader -ArgumentList '--game', "`"$Game\Bin64`"", '--plugin', "`"$plugin`"", '-appdata', "`"$AppData`"", '-nosplash', '-skipintro' -WorkingDirectory (Split-Path $Loader) -PassThru

    if (-not $clientProcess.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $clientProcess.Id -Force
        "The client did not finish within $TimeoutSeconds s, and was stopped."
    }
    # The server's part ends once the client has signalled it is done.
    if (-not $serverProcess.WaitForExit(120 * 1000)) {
        Stop-Process -Id $serverProcess.Id -Force
        'The server did not end after the client was done, and was stopped.'
    }
}
finally {
    # Only the game and server this script started, and only where they are still running.
    if ($clientProcess -and -not $clientProcess.HasExited) { Stop-Process -Id $clientProcess.Id -Force }
    if ($serverProcess -and -not $serverProcess.HasExited) { Stop-Process -Id $serverProcess.Id -Force }
    foreach ($name in 'SIGNALS', 'PHASE', 'REPORT', 'JOIN', 'SHOTS') { Remove-Item "Env:SE_GAMETEST_$name" -ErrorAction SilentlyContinue }
    Restore-Workshop
}

# 6. The reports.
'{0:n0} s' -f ((Get-Date) - $began).TotalSeconds
$clean = $true
foreach ($one in $serverReport, $clientReport) {
    if (Test-Path $one) { Get-Content $one } else { "No report was written to $one." }
    if (-not ((Test-Path $one) -and (Select-String $one -Pattern '^finished .*, 0 failed$' -Quiet))) { $clean = $false }
}
if ($clean) { exit 0 }
exit 1
