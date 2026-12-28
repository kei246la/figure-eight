# Tries the finished app the way a player would, on GitHub's Windows computer. Pictures and answers go to $Out.
param([string]$Part, [string]$TestApp, [string]$Setup, [string]$Feed, [string]$Version, [string]$Out)
$ErrorActionPreference = 'Stop'; $here = $PSScriptRoot; $fail = @(); New-Item -ItemType Directory -Force $Out | Out-Null
$lib = Get-Content "$here\lib.js" -Raw
function Say($t) { Write-Host $t; Add-Content "$Out\answers.txt" $t }
function Check($name, $ok, $more = '') { if ($ok) { Say "ok    $name $more" } else { Say "WRONG $name $more"; $script:fail += $name } }
function Start-Game($id, $more = @{}) {
  $d = "$env:RUNNER_TEMP\run-$id"; New-Item -ItemType Directory -Force $d, "$d\saves" | Out-Null; Remove-Item "$d\out.txt", "$d\cmd.js" -ErrorAction SilentlyContinue
  $env:FIGURE_EIGHT_TEST = $d; $env:FIGURE_EIGHT_FOLDER = "$d\saves"; $env:FIGURE_EIGHT_ARGS = '--enable-unsafe-swiftshader --ignore-gpu-blocklist'; foreach ($k in $more.Keys) { Set-Item "env:$k" $more[$k] }
  $p = Start-Process "$TestApp\Figure Eight.exe" -PassThru; foreach ($k in $more.Keys) { Remove-Item "env:$k" }; return @{ dir = $d; p = $p }
}
function Ask($g, $js, $sec = 90, [switch]$Raw) {
  Remove-Item "$($g.dir)\out.txt" -ErrorAction SilentlyContinue; [IO.File]::WriteAllText("$($g.dir)\cmd.tmp", $(if ($Raw) { $js } else { "$lib`n$js" })); Move-Item "$($g.dir)\cmd.tmp" "$($g.dir)\cmd.js" -Force
  $t = Get-Date; while (((Get-Date) - $t).TotalSeconds -lt $sec) { if (Test-Path "$($g.dir)\out.txt") { Start-Sleep -Milliseconds 60; return [IO.File]::ReadAllText("$($g.dir)\out.txt") }; if ($g.p.HasExited) { return "the app is gone, code $($g.p.ExitCode)" }; Start-Sleep -Milliseconds 100 }; return 'no answer'
}
function Shot($g, $name) { Ask $g "shot $Out\$name.jpg" 40 -Raw | Out-Null }
function Desk($name) { Add-Type -AssemblyName System.Windows.Forms, System.Drawing; $b = [Windows.Forms.Screen]::PrimaryScreen.Bounds; $m = New-Object Drawing.Bitmap $b.Width, $b.Height; $g = [Drawing.Graphics]::FromImage($m); $g.CopyFromScreen($b.Location, [Drawing.Point]::Empty, $b.Size); $m.Save("$Out\$name.png"); $g.Dispose(); $m.Dispose() }
function Close-Game($g) { Ask $g 'close' 10 -Raw | Out-Null; $done = $g.p.WaitForExit(15000); if (-not $done) { Stop-Process -Id $g.p.Id -Force }; return $done }

Say "Windows: $((Get-CimInstance Win32_OperatingSystem).Caption) $([Environment]::OSVersion.Version)"
if ($Part -eq 'play') {
# the menus, a race, saves
$a = Start-Game 'a'
$r = Ask $a "await till(() => UI.name); const c = document.createElement('canvas').getContext('webgl2'), x = c && c.getExtension('WEBGL_debug_renderer_info'); return JSON.stringify({ ui: UI.name, app: Disk.app, win: Disk.win, v: Disk.version, gl: c ? c.getParameter(x ? x.UNMASKED_RENDERER_WEBGL : 7937) : 'none', size: [innerWidth, innerHeight, devicePixelRatio], fonts: document.fonts.size, errs, ua: navigator.userAgent })"; Say $r
Check 'the game starts' ($r -match '"win":true' -and $r -match "`"v`":`"$Version`"" -and $r -match '"errs":\[\]'); Shot $a '1-title'
$r = Ask $a "await prep('Tester', 3); await wait(1500); UI.go('saves'); await wait(1500); return UI.name + ' ' + (document.body.innerText.includes('this PC') && document.body.innerText.includes('Show in folder'))"; Check 'the save screen speaks Windows' ($r -eq 'saves true') $r; Shot $a '2-saves'
$r = Ask $a "UI.go('home'); await wait(1500); return UI.name"; Shot $a '3-home'; Desk '3-home-desktop'
$r = Ask $a "const b = [innerWidth, innerHeight]; Disk.tell({ do: 'full' }); await wait(4000); const c = [innerWidth, innerHeight, screen.width, screen.height, devicePixelRatio]; return JSON.stringify([b, c])"; Say $r; Desk '4-full-desktop'; $t = Ask $a "const l = [], t0 = performance.now(); while (performance.now() - t0 < 12000) { await new Promise(requestAnimationFrame); l.push(Math.round(performance.now() - t0)); } const h = document.querySelector('.hints').getBoundingClientRect(), c = document.getElementById('view'); return JSON.stringify([l.length, l.slice(0, 6), Math.round(h.bottom), innerHeight, c.width, c.height, c.clientHeight])"; Say $t; Desk '4-full-desktop-later'
$r2 = Ask $a "Disk.tell({ do: 'full' }); await till(() => innerHeight === $(($r | ConvertFrom-Json)[0][1]), 15000); return JSON.stringify([innerWidth, innerHeight])"; $q = $r | ConvertFrom-Json; Check 'full screen and back' ($q[1][1] -gt $q[0][1] -and $r2 -eq "[$($q[0][0]),$($q[0][1])]") $r2
$r = Ask $a "fe.G.set('circuit', 'jpn'); fe.G.set('quali', 'one'); fe.G.set('laps', 3); fe.G.begin('one'); const ok = await till(() => UI.name === 'board', 90000); return ok + ' ' + UI.name + ' ' + JSON.stringify(errs)" 120; Check 'qualifying opens' ($r -eq 'true board []') $r; Shot $a '5-qualifying'
$r = Ask $a "UI.now.on.end(); await till(() => UI.name === 'grid', 30000); await wait(1200); return UI.name" 60; Shot $a '6-grid'; Check 'the grid' ($r -eq 'grid') $r
$r = Ask $a "const b = [...UI.el.querySelectorAll('.acts button')].pop().getBoundingClientRect(); return JSON.stringify([innerWidth, innerHeight, Math.round(b.bottom), devicePixelRatio])"; $q = $r | ConvertFrom-Json; Check 'the start button is on the screen' ($q[2] -gt 100 -and $q[2] -lt $q[1]) $r
$r = Ask $a "UI.now.on.start(); await till(() => fe.state.race && fe.state.race.go, 60000); await skip(20); const p = fe.state.player; await wait(800); return JSON.stringify([fe.state.mode, p.s | 0, p.v | 0, fe.state.race.cars.length, errs])" 150; Say $r; $q = $r | ConvertFrom-Json; Check 'the race runs' ($q[0] -eq 'drive' -and $q[1] -gt 300 -and $q[3] -eq 22 -and $q[4].Count -eq 0); Shot $a '7-race'
$r = Ask $a "const t = performance.now(); let k = 0; await new Promise(r => { const f = () => { k++; performance.now() - t < 8000 ? requestAnimationFrame(f) : r(); }; f(); }); const ac = new AudioContext(), s = ac.state; const m = await fetch('music/cool.mp3').then(r => r.status + ' ' + r.headers.get('content-type')).catch(e => String(e)); return JSON.stringify([(k / (performance.now() - t) * 1000).toFixed(1) + ' pictures a second without a graphics card', s, m])" 60; Say $r; Check 'sound may play' ($r -match 'running')
$ok = Close-Game $a; $f = Get-ChildItem "$($a.dir)\saves\*.json" | ForEach-Object { "$($_.Name) $($_.Length)" }; Say ($f -join ', '); Check 'closing leaves the saves as files' ($ok -and $f.Count -ge 2)
$a = Start-Game 'a'; $r = Ask $a "await till(() => UI.name); if (UI.now.any) UI.now.any(); await wait(800); const q = Save.data.race; return JSON.stringify([fe.cfg.name, !!q, q && q.c, errs])"; Say $r; Check 'the stopped race is still there after a restart' ($r -match '"Tester",true')
$r = Ask $a "fe.test = .95; fe.G.resumeRace(); await till(() => fe.state.race && fe.state.player, 60000); await wait(2500); return JSON.stringify([UI.name, fe.state.player.s | 0, errs])" 90; Say $r; Check 'and goes on' ($r -match '"pause"' -and $r -match '\[\]\]$'); Shot $a '8-resumed'

[void](Close-Game $a)
}
if ($Part -eq 'friends') {
# two players on two copies of the app, straight from one to the other
# (they do not draw meanwhile: two copies at once are too much for a computer without a graphics card)
$a = Start-Game 'a'; $r = Ask $a "await prep('Tester', 3); fe.hold = true; return UI.name" 110; $b = Start-Game 'b'; $r = Ask $b "await prep('Friend', 7); fe.hold = true; return UI.name" 110; $r = Ask $a "Object.assign(fe.G.cfg, { circuit: 'mon', laps: 3, order: 'quali', eq: 'same', nai: true }); UI.go('online'); await wait(400); UI.now.on.open(); await till(() => UI.name === 'lobby' || OL.note, 40000); return UI.name === 'lobby' ? Net.code : 'not open: ' + OL.note" 80
if ($r -match '^[A-Z0-9]{5}$') {
  $c = $r; $r = Ask $b "UI.go('online'); await wait(400); UI.now.type('code', '$c', { value: '$c' }); UI.now.on.join(); await till(() => UI.name === 'lobby' || OL.note, 40000); await wait(1500); return JSON.stringify([UI.name, OL.note, OL.lob && OL.lob.seats.length, Math.round(Net.rtt)])" 80
  Check 'a friend joins the online room' ($r -match '^\["lobby","",2') $r; Shot $b '9-room'
} else { Check 'the online room opens' $false $r }
[void](Close-Game $b); [void](Close-Game $a)
}
if ($Part -eq 'update') {
# the maker's signature
Copy-Item "$Feed\latest.json" "$env:RUNNER_TEMP\a.json"; $bad = (Get-Content "$Feed\latest.json" -Raw) -replace '"body":"eyJ', '"body":"eyK'; [IO.File]::WriteAllText("$env:RUNNER_TEMP\b.json", $bad)
foreach ($x in 'a', 'b') { Start-Process "$TestApp\Figure Eight.exe" "--selftest $env:RUNNER_TEMP\$x.json" -Wait }
Check 'the real update letter is accepted' ((Get-Content "$env:RUNNER_TEMP\a.json.out") -eq $Version) (Get-Content "$env:RUNNER_TEMP\a.json.out"); Check 'a changed one is refused' ((Get-Content "$env:RUNNER_TEMP\b.json.out") -eq 'bad')
# an update, with a key made just for this test
$a = Start-Game 'a'; $r = Ask $a "await prep('Tester', 3); await wait(800); return UI.name"
$t = "$env:RUNNER_TEMP\feed"; New-Item -ItemType Directory -Force $t | Out-Null; Copy-Item "$Feed\game.zip" "$t\game.zip"; $ssl = 'C:\Program Files\Git\usr\bin\openssl.exe'; & $ssl genpkey -algorithm ed25519 -out "$t\k.pem"; & $ssl pkey -in "$t\k.pem" -pubout -outform DER -out "$t\k.der"
$body = @{ version = '9.9'; notes = 'Only a test.'; shell = 1; size = (Get-Item "$t\game.zip").Length; sha256 = (Get-FileHash "$t\game.zip" -Algorithm SHA256).Hash.ToLower() } | ConvertTo-Json -Compress; [IO.File]::WriteAllText("$t\body", $body); & $ssl pkeyutl -sign -rawin -inkey "$t\k.pem" -in "$t\body" -out "$t\sig"
@{ body = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$t\body")); sig = [Convert]::ToBase64String([IO.File]::ReadAllBytes("$t\sig")) } | ConvertTo-Json -Compress | Set-Content "$t\latest.json" -Encoding ascii
$der = [IO.File]::ReadAllBytes("$t\k.der"); $key = [Convert]::ToBase64String($der[($der.Length - 32)..($der.Length - 1)]); [void](Close-Game $a)
$a = Start-Game 'a' @{ FIGURE_EIGHT_FEED = $t; FIGURE_EIGHT_KEY = $key; FIGURE_EIGHT_ARGS = '' }
$r = Ask $a "await till(() => UI.name); const g = fe.state.renderer.getContext(), x = g.getExtension('WEBGL_debug_renderer_info'); return fe.cfg.gfx + ' ' + g.getParameter(x ? x.UNMASKED_RENDERER_WEBGL : 7937)"; Check 'a PC without a graphics card gets Light graphics' ($r -match '^light') $r
$r = Ask $a "await till(() => UI.name); const n = await Disk.tell({ do: 'look' }); return JSON.stringify(n)" 60; Check 'a new version is found' ($r -match '"state":"new"' -and $r -match '9\.9') $r
Ask $a "setTimeout(() => Disk.tell({ do: 'use' }), 300); return 1" 20 | Out-Null; Start-Sleep 6; $r = Ask $a "await till(() => UI.name); if (UI.now.any) UI.now.any(); await wait(1500); return Disk.version + ' ' + fe.cfg.name + ' ' + location.host + ' ' + JSON.stringify(errs)" 60; Check 'the new version runs with the same saves' ($r -match '^9\.9 Tester game-9-9' -and $r -match '\[\]$') $r
[void](Close-Game $a); $a = Start-Game 'a'; $r = Ask $a "await till(() => UI.name); return Disk.version"; Check 'and at the next start' ($r -eq '9.9') $r; [void](Close-Game $a)
Set-Content "$($a.dir)\saves\Local\Game\9.9.tries" '2' -NoNewline; $a = Start-Game 'a'; $r = Ask $a "await till(() => UI.name); return Disk.version"; Check 'a version that did not start is left alone' ($r -eq $Version) $r; [void](Close-Game $a)
}
if ($Part -eq 'install') {
# the real installer and the real app
$p = Start-Process $Setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=desktop' -Wait -PassThru; $exe = "$env:LOCALAPPDATA\Programs\Figure Eight\Figure Eight.exe"
Check 'the installer works' ($p.ExitCode -eq 0 -and (Test-Path $exe) -and (Test-Path "$([Environment]::GetFolderPath('Programs'))\Figure Eight.lnk") -and (Test-Path "$([Environment]::GetFolderPath('Desktop'))\Figure Eight.lnk")) (Get-Item $exe).VersionInfo.ProductVersion
$g = Start-Process $exe -PassThru; Start-Sleep 8; Desk '10-installed'; Start-Sleep 25; Desk '11-installed-later'; Check 'the installed app runs' (-not $g.HasExited) "$([math]::Round((Get-Process -Id $g.Id).WorkingSet64 / 1MB)) MB"
$second = Start-Process $exe -PassThru; Check 'a second start only shows the first' ($second.WaitForExit(8000) -and -not $g.HasExited)
[void]$g.CloseMainWindow(); Check 'it closes by itself' ($g.WaitForExit(12000)); $s = Get-ChildItem "$env:APPDATA\Figure Eight\*.json" -ErrorAction SilentlyContinue | ForEach-Object Name; Say "saves: $($s -join ', ')"
$u = Start-Process "$env:LOCALAPPDATA\Programs\Figure Eight\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru; Start-Sleep 4
Check 'removing it keeps the saves' ($u.ExitCode -eq 0 -and -not (Test-Path $exe) -and -not (Test-Path "$env:LOCALAPPDATA\Figure Eight") -and (Test-Path "$env:APPDATA\Figure Eight"))
}
if ($fail.Count) { Say "$($fail.Count) wrong"; exit 1 } else { Say 'all good' }
