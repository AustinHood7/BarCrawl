# Local read-only MCP smoke check. Run with PowerShell 7.
#requires -Version 7
$ErrorActionPreference = 'Stop'
$url = 'http://127.0.0.1:8080/mcp'
$headers = @{Accept='application/json, text/event-stream'}
function Invoke-UnityMessage($method,$params,$id) {
    $msg = @{jsonrpc='2.0';method=$method;params=$params}
    if ($null -ne $id) { $msg.id=$id }
    $r=Invoke-WebRequest $url -Method Post -Headers $headers -ContentType application/json -Body ($msg|ConvertTo-Json -Depth 9) -TimeoutSec 20
    if ($r.Headers['Mcp-Session-Id']) { $headers['Mcp-Session-Id']=[string]$r.Headers['Mcp-Session-Id'][0] }
    if ($null -eq $id) { return }
    $body=[string]$r.Content
    if ($body -match '(?m)^data: (.+)$') { $body=$Matches[1] }
    $answer=$body|ConvertFrom-Json
    if ($answer.error) { throw $answer.error.message }
    if ($answer.result.isError) { throw $answer.result.content[0].text }
    return $answer.result
}
try {
    $hello=Invoke-UnityMessage 'initialize' @{protocolVersion='2025-03-26';capabilities=@{};clientInfo=@{name='BarCrawlCheck';version='1.0'}} 1
    Invoke-UnityMessage 'notifications/initialized' @{} $null
    $scene=Invoke-UnityMessage 'tools/call' @{name='manage_scene';arguments=@{action='get_active'}} 2
    $active=$scene.content[0].text|ConvertFrom-Json
    if (!$active.success -or !$active.data.isLoaded -or $active.data.path -ne 'Assets/Scenes/Night_Greybox.unity') { throw "Check Unity project and scene. $($scene.content[0].text)" }
    "Unity MCP $($hello.serverInfo.version) | $($active.data.path) | dirty=$($active.data.isDirty)"
} finally {
    if ($headers['Mcp-Session-Id']) { Invoke-WebRequest $url -Method Delete -Headers $headers -TimeoutSec 5 | Out-Null }
}

$client=[Net.Sockets.TcpClient]::new()
try {
    $client.Connect('127.0.0.1',9876)
    $stream=$client.GetStream()
    $stream.ReadTimeout=5000
    $bytes=[Text.Encoding]::UTF8.GetBytes('{"type":"get_scene_info","params":{}}')
    $stream.Write($bytes,0,$bytes.Length)
    $buf=[byte[]]::new(8192)
    $data=[IO.MemoryStream]::new()
    do {
        $n=$stream.Read($buf,0,$buf.Length)
        if (!$n -or $data.Length -gt 4194304) { throw 'Invalid Blender response' }
        $data.Write($buf,0,$n)
        try { $reply=[Text.Encoding]::UTF8.GetString($data.ToArray())|ConvertFrom-Json } catch { $reply=$null }
    } until ($reply)
    if ($reply.status -ne 'success') { throw 'Blender scene query failed' }
    "Blender add-on | $($reply.result.name) | $($reply.result.object_count) objects"
} finally { $client.Dispose() }
