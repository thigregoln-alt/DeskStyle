# Abre o Aro num Windows a serio (o do GitHub) antes de o publicar. Se nao abrir, ou se o fundo
# animado nao tocar, a compilacao para aqui e nenhum PC recebe esta versao.
$ErrorActionPreference = "Stop"
$pasta = "$env:LOCALAPPDATA\Aro"
$registo = "$pasta\registo.txt"
$fotos = "$PWD\teste"
New-Item -ItemType Directory -Force "$pasta\fundos", "$env:APPDATA\Aro", $fotos | Out-Null
Copy-Item Fundos\*.mp4 "$pasta\fundos"
'{"Versao":3,"PrimeiraVez":false,"AtualizarSozinho":false,"IniciarComWindows":false}' | Set-Content "$env:APPDATA\Aro\definicoes.json" -Encoding ascii

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
function Fotografar($nome) {
    $r = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $b = New-Object System.Drawing.Bitmap $r.Width, $r.Height
    $g = [System.Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen(0, 0, 0, 0, $b.Size)
    $g.Dispose()
    $b.Save("$fotos\$nome.png")
    return $b
}
# quantos pontos mudaram, numa grelha
function Comparar($a, $b) {
    $n = 0
    for ($y = 0; $y -lt $a.Height; $y += 8) {
        for ($x = 0; $x -lt $a.Width; $x += 8) {
            if ($a.GetPixel($x, $y).ToArgb() -ne $b.GetPixel($x, $y).ToArgb()) { $n++ }
        }
    }
    return $n
}

Write-Host "Windows: $([Environment]::OSVersion.Version)"
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe; Start-Sleep 8 }
(New-Object -ComObject Shell.Application).MinimizeAll()
Start-Sleep 2
$antes = Fotografar "0-antes"

$aro = Start-Process "$PWD\publicar\Aro.exe" -PassThru
Start-Sleep 12
$a = Fotografar "1-aberto"
Start-Sleep 1
$b = Fotografar "2-um-segundo-depois"
# o video tem 16 segundos: isto ja e na segunda volta
Start-Sleep 12
$c = Fotografar "3-segunda-volta"
Start-Sleep 1
$d = Fotografar "4-segunda-volta"
$aro.Refresh()
$vivo = -not $aro.HasExited
if ($vivo) { Write-Host ("Memoria: {0:N0} MB   CPU: {1:N1} s" -f ($aro.WorkingSet64 / 1MB), $aro.TotalProcessorTime.TotalSeconds) }

Write-Host "---- registo.txt"
$texto = if (Test-Path $registo) { Get-Content $registo -Raw } else { "" }
Write-Host $texto
$mexe1 = Comparar $a $b
$mexe2 = Comparar $c $d
Write-Host "Pontos que mudaram: com o fundo $(Comparar $antes $a), em 1 s $mexe1, na segunda volta $mexe2"

if ($vivo) { Stop-Process -Id $aro.Id -Force }
if (-not $vivo) { throw "O Aro fechou-se sozinho" }
if ($texto -notmatch "a tocar num ecra") { throw "O fundo animado nao tocou" }
if ($mexe1 -lt 50 -or $mexe2 -lt 50) { throw "O fundo animado esta parado" }
Write-Host "Tudo bem"
